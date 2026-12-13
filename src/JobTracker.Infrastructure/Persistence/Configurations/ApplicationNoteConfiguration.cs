using JobTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobTracker.Infrastructure.Persistence.Configurations;

internal sealed class ApplicationNoteConfiguration : IEntityTypeConfiguration<ApplicationNote>
{
    public void Configure(EntityTypeBuilder<ApplicationNote> builder)
    {
        builder.ToTable("application_notes", t =>
            t.HasCheckConstraint("ck_application_notes_content_not_blank", "btrim(content) <> ''"));

        builder.ConfigureBase();

        builder.Property(n => n.JobApplicationId).IsRequired();
        builder.Property(n => n.Content).HasMaxLength(ApplicationNote.ContentMaxLength).IsRequired();

        // A single application's log, newest first.
        builder.HasIndex(n => new { n.JobApplicationId, n.CreatedAtUtc });
    }
}
