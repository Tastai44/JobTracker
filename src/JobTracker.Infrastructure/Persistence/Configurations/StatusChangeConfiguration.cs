using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobTracker.Infrastructure.Persistence.Configurations;

internal sealed class StatusChangeConfiguration : IEntityTypeConfiguration<StatusChange>
{
    public void Configure(EntityTypeBuilder<StatusChange> builder)
    {
        var statuses = Enum.GetNames<ApplicationStatus>();

        builder.ToTable("status_changes", t =>
        {
            t.HasCheckConstraint("ck_status_changes_to_status", EnumCheck.Sql("to_status", statuses));
            t.HasCheckConstraint("ck_status_changes_from_status",
                $"from_status IS NULL OR {EnumCheck.Sql("from_status", statuses)}");
            t.HasCheckConstraint("ck_status_changes_from_differs_from_to",
                "from_status IS NULL OR from_status <> to_status");
        });

        builder.ConfigureBase();

        builder.Property(s => s.JobApplicationId).IsRequired();
        builder.Property(s => s.FromStatus).HasConversion<string>().HasMaxLength(EnumCheck.MaxLength);
        builder.Property(s => s.ToStatus).HasConversion<string>().HasMaxLength(EnumCheck.MaxLength).IsRequired();
        builder.Property(s => s.ChangedAtUtc).IsRequired();
        builder.Property(s => s.Note).HasMaxLength(JobApplication.NotesMaxLength);

        builder.HasIndex(s => new { s.JobApplicationId, s.ChangedAtUtc });
    }
}
