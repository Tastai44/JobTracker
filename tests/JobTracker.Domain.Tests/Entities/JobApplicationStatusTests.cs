using JobTracker.Domain.Common;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;

namespace JobTracker.Domain.Tests.Entities;

public class JobApplicationStatusTests
{
    [Theory]
    [InlineData(ApplicationStatus.Wishlist, ApplicationStatus.Applied)]
    [InlineData(ApplicationStatus.Wishlist, ApplicationStatus.Withdrawn)]
    [InlineData(ApplicationStatus.Applied, ApplicationStatus.Interviewing)]
    [InlineData(ApplicationStatus.Applied, ApplicationStatus.Offer)]
    [InlineData(ApplicationStatus.Applied, ApplicationStatus.Rejected)]
    [InlineData(ApplicationStatus.Applied, ApplicationStatus.Withdrawn)]
    [InlineData(ApplicationStatus.Interviewing, ApplicationStatus.Offer)]
    [InlineData(ApplicationStatus.Interviewing, ApplicationStatus.Rejected)]
    [InlineData(ApplicationStatus.Interviewing, ApplicationStatus.Withdrawn)]
    [InlineData(ApplicationStatus.Offer, ApplicationStatus.Accepted)]
    [InlineData(ApplicationStatus.Offer, ApplicationStatus.Declined)]
    [InlineData(ApplicationStatus.Offer, ApplicationStatus.Rejected)]
    public void ChangeStatus_AllowedTransition_UpdatesStatusAndHistory(ApplicationStatus from, ApplicationStatus to)
    {
        var app = TestData.InStatus(from);
        var historyCount = app.StatusHistory.Count;

        app.ChangeStatus(to, "note");

        Assert.Equal(to, app.Status);
        Assert.Equal(historyCount + 1, app.StatusHistory.Count);
        var last = app.StatusHistory.Last();
        Assert.Equal(from, last.FromStatus);
        Assert.Equal(to, last.ToStatus);
        Assert.Equal("note", last.Note);
    }

    [Theory]
    [InlineData(ApplicationStatus.Wishlist, ApplicationStatus.Interviewing)]
    [InlineData(ApplicationStatus.Wishlist, ApplicationStatus.Offer)]
    [InlineData(ApplicationStatus.Wishlist, ApplicationStatus.Rejected)]
    [InlineData(ApplicationStatus.Applied, ApplicationStatus.Wishlist)]
    [InlineData(ApplicationStatus.Applied, ApplicationStatus.Accepted)]
    [InlineData(ApplicationStatus.Interviewing, ApplicationStatus.Applied)]
    [InlineData(ApplicationStatus.Offer, ApplicationStatus.Interviewing)]
    [InlineData(ApplicationStatus.Offer, ApplicationStatus.Withdrawn)]
    [InlineData(ApplicationStatus.Accepted, ApplicationStatus.Withdrawn)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Applied)]
    [InlineData(ApplicationStatus.Withdrawn, ApplicationStatus.Wishlist)]
    [InlineData(ApplicationStatus.Declined, ApplicationStatus.Accepted)]
    public void ChangeStatus_DisallowedTransition_Throws(ApplicationStatus from, ApplicationStatus to)
    {
        var app = TestData.InStatus(from);

        var ex = Assert.Throws<BusinessConflictException>(() => app.ChangeStatus(to));

        Assert.Contains($"from {from} to {to}", ex.Message);
        Assert.Equal(from, app.Status);
    }

    [Fact]
    public void ChangeStatus_ToSameStatus_Throws()
    {
        var app = TestData.AppliedApplication();

        Assert.Throws<BusinessConflictException>(() => app.ChangeStatus(ApplicationStatus.Applied));
    }

    [Fact]
    public void ChangeStatus_ToUndefinedStatus_Throws()
    {
        var app = TestData.NewApplication();

        Assert.Throws<DomainException>(() => app.ChangeStatus((ApplicationStatus)42));
    }

    [Fact]
    public void MarkAsApplied_SetsAppliedDate()
    {
        var app = TestData.NewApplication();

        app.MarkAsApplied(TestData.AppliedOn);

        Assert.Equal(ApplicationStatus.Applied, app.Status);
        Assert.Equal(TestData.AppliedOn, app.AppliedOn);
    }

    [Fact]
    public void MarkAsApplied_WhenNotInWishlist_Throws()
    {
        var app = TestData.AppliedApplication();

        Assert.Throws<BusinessConflictException>(() => app.MarkAsApplied(TestData.AppliedOn));
    }

    [Fact]
    public void ChangeStatus_ToApplied_DefaultsAppliedDateToToday()
    {
        var app = TestData.NewApplication();

        app.ChangeStatus(ApplicationStatus.Applied);

        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow), app.AppliedOn);
    }

    [Theory]
    [InlineData(ApplicationStatus.Accepted)]
    [InlineData(ApplicationStatus.Declined)]
    [InlineData(ApplicationStatus.Rejected)]
    [InlineData(ApplicationStatus.Withdrawn)]
    public void TerminalStatus_ClosesApplication(ApplicationStatus terminal)
    {
        var app = TestData.InStatus(terminal);

        Assert.True(app.IsClosed);
        Assert.NotNull(app.ClosedAtUtc);
    }

    [Theory]
    [InlineData(ApplicationStatus.Wishlist)]
    [InlineData(ApplicationStatus.Applied)]
    [InlineData(ApplicationStatus.Interviewing)]
    [InlineData(ApplicationStatus.Offer)]
    public void NonTerminalStatus_IsOpen(ApplicationStatus status)
    {
        var app = TestData.InStatus(status);

        Assert.False(app.IsClosed);
        Assert.Null(app.ClosedAtUtc);
    }

    [Fact]
    public void ClosingApplication_CancelsPendingInterviews()
    {
        var app = TestData.InterviewingApplication();
        var done = app.ScheduleInterview(InterviewType.Technical, TestData.InterviewAt.AddDays(3));
        app.RecordInterviewOutcome(done.Id, InterviewOutcome.Passed);
        app.ScheduleInterview(InterviewType.Final, TestData.InterviewAt.AddDays(7));

        app.ChangeStatus(ApplicationStatus.Rejected);

        Assert.Equal(InterviewOutcome.Passed, app.Interviews.Single(i => i.Id == done.Id).Outcome);
        Assert.All(app.Interviews.Where(i => i.Id != done.Id),
            i => Assert.Equal(InterviewOutcome.Cancelled, i.Outcome));
    }

    [Fact]
    public void StatusHistory_RecordsFullJourney()
    {
        var app = TestData.NewApplication();
        app.MarkAsApplied(TestData.AppliedOn);
        app.ScheduleInterview(InterviewType.PhoneScreen, TestData.InterviewAt);
        app.ChangeStatus(ApplicationStatus.Offer);
        app.ChangeStatus(ApplicationStatus.Accepted);

        Assert.Equal(
            [ApplicationStatus.Wishlist, ApplicationStatus.Applied, ApplicationStatus.Interviewing,
             ApplicationStatus.Offer, ApplicationStatus.Accepted],
            app.StatusHistory.Select(h => h.ToStatus));
    }

    [Fact]
    public void CanTransition_ReflectsRules()
    {
        Assert.True(JobApplication.CanTransition(ApplicationStatus.Offer, ApplicationStatus.Accepted));
        Assert.False(JobApplication.CanTransition(ApplicationStatus.Accepted, ApplicationStatus.Offer));
    }
}
