using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using JobTracker.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobTracker.Infrastructure.Persistence.Configurations;

internal sealed class JobApplicationConfiguration : IEntityTypeConfiguration<JobApplication>
{
    public const string ConcurrencyTokenProperty = "Version";

    public void Configure(EntityTypeBuilder<JobApplication> builder)
    {
        builder.ToTable("job_applications", t =>
        {
            t.HasCheckConstraint("ck_job_applications_salary_min_non_negative", "salary_min IS NULL OR salary_min >= 0");
            t.HasCheckConstraint("ck_job_applications_salary_max_non_negative", "salary_max IS NULL OR salary_max >= 0");
            t.HasCheckConstraint("ck_job_applications_salary_min_lte_max",
                "salary_min IS NULL OR salary_max IS NULL OR salary_min <= salary_max");
            t.HasCheckConstraint("ck_job_applications_salary_currency_iso",
                "salary_currency IS NULL OR salary_currency ~ '^[A-Z]{3}$'");
            t.HasCheckConstraint("ck_job_applications_status",
                EnumCheck.Sql("status", Enum.GetNames<ApplicationStatus>()));
            t.HasCheckConstraint("ck_job_applications_work_mode",
                EnumCheck.Sql("work_mode", Enum.GetNames<WorkMode>()));
            t.HasCheckConstraint("ck_job_applications_employment_type",
                EnumCheck.Sql("employment_type", Enum.GetNames<EmploymentType>()));
            // A closed (terminal) application always has a closed timestamp, and an open one never does.
            t.HasCheckConstraint("ck_job_applications_closed_at_matches_status",
                "(status IN ('Accepted','Declined','Rejected','Withdrawn')) = (closed_at_utc IS NOT NULL)");
        });

        builder.ConfigureBase();

        builder.Property(a => a.JobTitle).HasMaxLength(JobApplication.JobTitleMaxLength).IsRequired();
        builder.Property(a => a.JobUrl).HasMaxLength(2048);
        builder.Property(a => a.Location).HasMaxLength(JobApplication.LocationMaxLength);
        builder.Property(a => a.Notes).HasMaxLength(JobApplication.NotesMaxLength);

        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(EnumCheck.MaxLength).IsRequired();
        builder.Property(a => a.WorkMode).HasConversion<string>().HasMaxLength(EnumCheck.MaxLength).IsRequired();
        builder.Property(a => a.EmploymentType).HasConversion<string>().HasMaxLength(EnumCheck.MaxLength).IsRequired();

        builder.Property(a => a.AppliedOn);
        builder.Property(a => a.ClosedAtUtc);

        builder.OwnsOne(a => a.Salary, salary =>
        {
            salary.Property(s => s.Min).HasColumnName("salary_min").HasPrecision(12, 2);
            salary.Property(s => s.Max).HasColumnName("salary_max").HasPrecision(12, 2);
            salary.Property(s => s.Currency).HasColumnName("salary_currency").HasMaxLength(3).IsFixedLength();
        });
        builder.Navigation(a => a.Salary).IsRequired(false);

        builder.Property(a => a.OwnerId).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(a => a.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        // Company is a separate aggregate: reference by id only, and never delete a company that still has applications.
        // The key includes the owner, so the database itself guarantees an application's company has the same owner.
        // NO ACTION (checked at the end of the statement) rather than RESTRICT, so deleting a user can cascade to both
        // their companies and their applications in one statement.
        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(a => new { a.CompanyId, a.OwnerId })
            .HasPrincipalKey(c => new { c.Id, c.OwnerId })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasMany(a => a.Interviews)
            .WithOne()
            .HasForeignKey(i => i.JobApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Interviews).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(a => a.StatusHistory)
            .WithOne()
            .HasForeignKey(s => s.JobApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.StatusHistory).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(a => a.NoteLog)
            .WithOne()
            .HasForeignKey(n => n.JobApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.NoteLog).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Optimistic concurrency on the aggregate root, using PostgreSQL's xmin system column (no schema change).
        // Every change to the aggregate (including its interviews and notes) touches the root, so two requests that
        // load the same version and both save it can't both win: e.g. two status changes from the same status.
        builder.Property<uint>(ConcurrencyTokenProperty)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.Ignore(a => a.IsClosed);

        // Every query is filtered by owner (query filter), so list and dashboard indexes lead with owner_id:
        // status filter and per-status counts, applied-date ranges and sorting, and created-date sorting.
        // (owner_id, status) also serves the owner_id foreign key, so EF Core adds no separate index for it.
        builder.HasIndex(a => new { a.OwnerId, a.Status });
        builder.HasIndex(a => new { a.OwnerId, a.AppliedOn });
        builder.HasIndex(a => new { a.OwnerId, a.CreatedAtUtc });
        // The (company_id, owner_id) foreign key gets its own index by convention; it serves company filters and the
        // per-company application counts.
        // Two expression indexes can't be expressed in the model and are created in the AddQueryIndexes migration:
        // ix_job_applications_owner_last_activity (the "Recent" sort) and ix_job_applications_job_title_trgm (search).
    }
}
