using JobTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobTracker.Application.Common.Interfaces;

/// <summary>
/// Persistence abstraction used by application services. Implemented by the EF Core context in Infrastructure,
/// so the Application layer depends on EF Core's query API but not on PostgreSQL.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Company> Companies { get; }
    DbSet<JobApplication> JobApplications { get; }
    DbSet<Interview> Interviews { get; }
    DbSet<StatusChange> StatusChanges { get; }
    DbSet<ApplicationNote> ApplicationNotes { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
