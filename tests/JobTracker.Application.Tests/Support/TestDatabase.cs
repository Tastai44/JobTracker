using JobTracker.Application.Common.Interfaces;
using JobTracker.Domain.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.Tests.Support;

/// <summary>
/// An in-memory SQLite database for testing application services without PostgreSQL or Docker.
/// The model mirrors what the services rely on in production: per-owner query filters, the job application aggregate
/// with its child collections, and the owned salary. PostgreSQL-specific parts (column types, check constraints,
/// trigram indexes, the xmin concurrency token) are covered by the API integration tests instead.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<TestDbContext> _options;

    public TestDatabase()
    {
        _connection.Open(); // The in-memory database lives as long as this connection.
        _options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite(_connection).Options;
        using var db = CreateContext();
        db.Database.EnsureCreated();
    }

    /// <summary>The user the next contexts act for, as the API's ICurrentUser would report it. Null is anonymous.</summary>
    public TestCurrentUser CurrentUser { get; } = new() { UserId = Guid.NewGuid() };

    /// <summary>A new context, like the one a single request gets.</summary>
    public TestDbContext CreateContext() => new(_options, CurrentUser);

    public void Dispose() => _connection.Dispose();
}

public sealed class TestCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options, ICurrentUser currentUser)
    : DbContext(options), IApplicationDbContext
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<StatusChange> StatusChanges => Set<StatusChange>();
    public DbSet<ApplicationNote> ApplicationNotes => Set<ApplicationNote>();

    private Guid CurrentUserId => currentUser.UserId ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Ids come from the domain (ValueGeneratedNever), so a new child added to a tracked aggregate is inserted, not updated.
        modelBuilder.Entity<Company>(company =>
        {
            company.Property(c => c.Id).ValueGeneratedNever();
            company.HasIndex(c => new { c.OwnerId, c.NormalizedName }).IsUnique();
            company.HasQueryFilter(c => c.OwnerId == CurrentUserId);
        });

        modelBuilder.Entity<JobApplication>(application =>
        {
            application.Property(a => a.Id).ValueGeneratedNever();
            application.OwnsOne(a => a.Salary, salary =>
            {
                // Get-only properties aren't mapped by convention.
                salary.Property(s => s.Min);
                salary.Property(s => s.Max);
                salary.Property(s => s.Currency);
            });
            application.Navigation(a => a.Salary).IsRequired(false);
            application.HasMany(a => a.Interviews).WithOne().HasForeignKey(i => i.JobApplicationId);
            application.HasMany(a => a.StatusHistory).WithOne().HasForeignKey(s => s.JobApplicationId);
            application.HasMany(a => a.NoteLog).WithOne().HasForeignKey(n => n.JobApplicationId);
            application.Ignore(a => a.IsClosed);
            application.HasQueryFilter(a => a.OwnerId == CurrentUserId);
        });

        modelBuilder.Entity<Interview>(interview =>
        {
            interview.Property(i => i.Id).ValueGeneratedNever();
            interview.Ignore(i => i.IsPending);
        });
        modelBuilder.Entity<StatusChange>().Property(s => s.Id).ValueGeneratedNever();
        modelBuilder.Entity<ApplicationNote>().Property(n => n.Id).ValueGeneratedNever();
    }
}
