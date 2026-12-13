using JobTracker.Domain.Entities;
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

        builder.Property(c => c.Name).HasMaxLength(Company.NameMaxLength).IsRequired();
        builder.Property(c => c.NormalizedName).HasMaxLength(Company.NameMaxLength).IsRequired();
        builder.Property(c => c.Website).HasMaxLength(Company.WebsiteMaxLength);
        builder.Property(c => c.Industry).HasMaxLength(Company.IndustryMaxLength);
        builder.Property(c => c.Location).HasMaxLength(Company.LocationMaxLength);
        builder.Property(c => c.Notes).HasMaxLength(Company.NotesMaxLength);

        // Company names are unique regardless of case; also serves name search and sorting.
        builder.HasIndex(c => c.NormalizedName).IsUnique();
    }
}
