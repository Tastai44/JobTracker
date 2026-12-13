using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobTracker.Infrastructure.Persistence.Configurations;

internal sealed class InterviewConfiguration : IEntityTypeConfiguration<Interview>
{
    public void Configure(EntityTypeBuilder<Interview> builder)
    {
        builder.ToTable("interviews", t =>
        {
            t.HasCheckConstraint("ck_interviews_type", EnumCheck.Sql("type", Enum.GetNames<InterviewType>()));
            t.HasCheckConstraint("ck_interviews_outcome", EnumCheck.Sql("outcome", Enum.GetNames<InterviewOutcome>()));
        });

        builder.ConfigureBase();

        builder.Property(i => i.JobApplicationId).IsRequired();
        builder.Property(i => i.Type).HasConversion<string>().HasMaxLength(EnumCheck.MaxLength).IsRequired();
        builder.Property(i => i.Outcome).HasConversion<string>().HasMaxLength(EnumCheck.MaxLength).IsRequired();
        builder.Property(i => i.ScheduledAtUtc).IsRequired();
        builder.Property(i => i.Location).HasMaxLength(Interview.LocationMaxLength);
        builder.Property(i => i.Notes).HasMaxLength(Interview.NotesMaxLength);

        builder.Ignore(i => i.IsPending);

        // Per-application timeline, plus "upcoming interviews" across all applications.
        builder.HasIndex(i => new { i.JobApplicationId, i.ScheduledAtUtc });
        builder.HasIndex(i => i.ScheduledAtUtc)
            .HasFilter("outcome = 'Pending'")
            .HasDatabaseName("ix_interviews_pending_scheduled_at_utc");
    }
}
