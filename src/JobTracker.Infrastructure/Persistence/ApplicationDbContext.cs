using JobTracker.Application.Common.Interfaces;
using JobTracker.Domain.Entities;
using JobTracker.Infrastructure.Identity;
using JobTracker.Infrastructure.Persistence.Converters;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Infrastructure.Persistence;

/// <summary>
/// The application's data plus the ASP.NET Core Identity user tables (users only, no roles).
/// Companies and job applications are filtered to the current user in every query; see <see cref="CurrentUserId"/>.
/// </summary>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ICurrentUser currentUser)
    : IdentityUserContext<ApplicationUser, Guid>(options), IApplicationDbContext
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<StatusChange> StatusChanges => Set<StatusChange>();
    public DbSet<ApplicationNote> ApplicationNotes => Set<ApplicationNote>();
    internal DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>
    /// The user whose data this context can see. EF Core reads it each time a query runs, so the cached model is shared
    /// safely between requests. An anonymous context gets <see cref="Guid.Empty"/>, which matches no rows (fail closed).
    /// </summary>
    internal Guid CurrentUserId => currentUser.UserId ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder); // Identity tables

        // Trigram indexes for case-insensitive "contains" searches.
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        // Ownership: every query on these aggregates, including updates, deletes and counts, only sees the current
        // user's rows. Interviews, status changes and notes are reached only through their (filtered) job application.
        modelBuilder.Entity<Company>().HasQueryFilter(c => c.OwnerId == CurrentUserId);
        modelBuilder.Entity<JobApplication>().HasQueryFilter(a => a.OwnerId == CurrentUserId);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // PostgreSQL "timestamp with time zone" only accepts UTC values; normalise every DateTime on the way in and out.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }
}
