using JobTracker.Domain.Entities;
using JobTracker.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobTracker.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("companies", t =>
        {
            t.HasCheckConstraint("ck_companies_normalized_name_matches_name", "normalized_name = upper(btrim(name))");
        });

        builder.ConfigureBase();

        builder.Property(c => c.OwnerId).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(c => c.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(c => c.Name).HasMaxLength(Company.NameMaxLength).IsRequired();
        builder.Property(c => c.NormalizedName).HasMaxLength(Company.NameMaxLength).IsRequired();
        builder.Property(c => c.Website).HasMaxLength(Company.WebsiteMaxLength);
        builder.Property(c => c.Industry).HasMaxLength(Company.IndustryMaxLength);
        builder.Property(c => c.Location).HasMaxLength(Company.LocationMaxLength);
        builder.Property(c => c.Notes).HasMaxLength(Company.NotesMaxLength);

        // Company names are unique per owner regardless of case; also serves sorting by name.
        builder.HasIndex(c => new { c.OwnerId, c.NormalizedName }).IsUnique();

        // "Contains" search (LIKE '%TERM%') on the upper-cased name, for company and application searches.
        builder.HasIndex(c => c.NormalizedName)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasDatabaseName("ix_companies_normalized_name_trgm");
    }
}
