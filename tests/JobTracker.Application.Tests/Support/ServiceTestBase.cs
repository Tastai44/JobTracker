using JobTracker.Application.Companies;
using JobTracker.Application.Dashboard;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Application.Notes;
using Microsoft.Extensions.Time.Testing;

namespace JobTracker.Application.Tests.Support;

/// <summary>
/// Builds application services the way dependency injection does, each over a fresh context (one per "request") on a
/// shared in-memory database. The clock is fixed in the past, so dates are deterministic and never "in the future"
/// for validators that check against the real date.
/// </summary>
public abstract class ServiceTestBase : IDisposable
{
    protected static readonly DateTimeOffset Now = new(2026, 11, 20, 2, 0, 0, TimeSpan.Zero);
    protected static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private readonly List<TestDbContext> _contexts = [];

    protected TestDatabase Database { get; } = new();
    protected FakeTimeProvider Clock { get; } = new(Now);

    /// <summary>The user services act for. Set to another id (or null for anonymous) to switch users.</summary>
    protected Guid? CurrentUserId
    {
        get => Database.CurrentUser.UserId;
        set => Database.CurrentUser.UserId = value;
    }

    protected TestDbContext NewContext()
    {
        var context = Database.CreateContext();
        _contexts.Add(context);
        return context;
    }

    protected CompanyService Companies() => new(NewContext(), Database.CurrentUser,
        new CompanyQueryValidator(), new CreateCompanyRequestValidator(), new UpdateCompanyRequestValidator());

    protected JobApplicationService Applications() => new(NewContext(), Database.CurrentUser,
        new JobApplicationQueryValidator(), new CreateJobApplicationRequestValidator(), new UpdateJobApplicationRequestValidator(),
        new UpdateNotesRequestValidator(), new ChangeStatusRequestValidator());

    protected InterviewService Interviews() => new(NewContext(),
        new ScheduleInterviewRequestValidator(), new UpdateInterviewRequestValidator(), new RecordInterviewOutcomeRequestValidator());

    protected ApplicationNoteService Notes() => new(NewContext(), new ApplicationNoteRequestValidator());

    protected InterviewQueryService InterviewQueries() => new(NewContext(), Clock,
        new InterviewQueryValidator(), new UpcomingInterviewQueryValidator());

    protected DashboardService Dashboard() => new(NewContext(), InterviewQueries(), Clock, new DashboardQueryValidator());

    protected async Task<CompanyDto> CreateCompanyAsync(string name = "Canva", string? industry = null) =>
        await Companies().CreateAsync(new CreateCompanyRequest(name, Industry: industry));

    protected async Task<JobApplicationDto> CreateApplicationAsync(
        Guid companyId, string title = "Engineer", DateOnly? appliedOn = null) =>
        await Applications().CreateAsync(new CreateJobApplicationRequest(companyId, title, AppliedOn: appliedOn));

    public void Dispose()
    {
        foreach (var context in _contexts)
            context.Dispose();
        Database.Dispose();
        GC.SuppressFinalize(this);
    }
}
