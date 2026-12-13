using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;

namespace JobTracker.Domain.Tests;

internal static class TestData
{
    public static readonly Guid OwnerId = Guid.NewGuid();
    public static readonly Guid CompanyId = Guid.NewGuid();
    public static readonly DateOnly AppliedOn = new(2026, 11, 2);
    public static readonly DateTime InterviewAt = new(2026, 11, 10, 1, 0, 0, DateTimeKind.Utc);

    public static JobApplication NewApplication() =>
        JobApplication.Create(OwnerId, CompanyId, "Graduate Software Engineer");

    public static JobApplication AppliedApplication()
    {
        var app = NewApplication();
        app.MarkAsApplied(AppliedOn);
        return app;
    }

    public static JobApplication InterviewingApplication()
    {
        var app = AppliedApplication();
        app.ScheduleInterview(InterviewType.PhoneScreen, InterviewAt);
        return app;
    }

    public static JobApplication InStatus(ApplicationStatus status)
    {
        var app = NewApplication();
        foreach (var step in PathTo(status))
            app.ChangeStatus(step);
        return app;
    }

    private static ApplicationStatus[] PathTo(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Wishlist => [],
        ApplicationStatus.Applied => [ApplicationStatus.Applied],
        ApplicationStatus.Interviewing => [ApplicationStatus.Applied, ApplicationStatus.Interviewing],
        ApplicationStatus.Offer => [ApplicationStatus.Applied, ApplicationStatus.Offer],
        ApplicationStatus.Accepted => [ApplicationStatus.Applied, ApplicationStatus.Offer, ApplicationStatus.Accepted],
        ApplicationStatus.Declined => [ApplicationStatus.Applied, ApplicationStatus.Offer, ApplicationStatus.Declined],
        ApplicationStatus.Rejected => [ApplicationStatus.Applied, ApplicationStatus.Rejected],
        ApplicationStatus.Withdrawn => [ApplicationStatus.Withdrawn],
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
}
