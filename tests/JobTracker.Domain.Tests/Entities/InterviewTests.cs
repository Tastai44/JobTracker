using JobTracker.Domain.Common;
using JobTracker.Domain.Enums;

namespace JobTracker.Domain.Tests.Entities;

public class InterviewTests
{
    [Fact]
    public void ScheduleInterview_OnAppliedApplication_MovesToInterviewing()
    {
        var app = TestData.AppliedApplication();

        var interview = app.ScheduleInterview(InterviewType.PhoneScreen, TestData.InterviewAt, " Zoom ", "Recruiter call");

        Assert.Equal(ApplicationStatus.Interviewing, app.Status);
        Assert.Same(interview, Assert.Single(app.Interviews));
        Assert.Equal(app.Id, interview.JobApplicationId);
        Assert.Equal("Zoom", interview.Location);
        Assert.Equal(InterviewOutcome.Pending, interview.Outcome);
        Assert.Equal(ApplicationStatus.Interviewing, app.StatusHistory.Last().ToStatus);
    }

    [Fact]
    public void ScheduleInterview_WhenAlreadyInterviewing_AddsWithoutStatusChange()
    {
        var app = TestData.InterviewingApplication();
        var historyCount = app.StatusHistory.Count;

        app.ScheduleInterview(InterviewType.Technical, TestData.InterviewAt.AddDays(5));

        Assert.Equal(2, app.Interviews.Count);
        Assert.Equal(historyCount, app.StatusHistory.Count);
    }

    [Theory]
    [InlineData(ApplicationStatus.Wishlist)]
    [InlineData(ApplicationStatus.Offer)]
    [InlineData(ApplicationStatus.Rejected)]
    [InlineData(ApplicationStatus.Withdrawn)]
    [InlineData(ApplicationStatus.Accepted)]
    public void ScheduleInterview_InWrongStatus_Throws(ApplicationStatus status)
    {
        var app = TestData.InStatus(status);

        Assert.Throws<DomainException>(() => app.ScheduleInterview(InterviewType.Video, DateTime.UtcNow.AddDays(1)));
    }

    [Fact]
    public void ScheduleInterview_BeforeAppliedDate_Throws()
    {
        var app = TestData.AppliedApplication();
        var beforeApplied = TestData.AppliedOn.AddDays(-1).ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);

        Assert.Throws<DomainException>(() => app.ScheduleInterview(InterviewType.Video, beforeApplied));
    }

    [Fact]
    public void ScheduleInterview_WithUndefinedType_Throws()
    {
        var app = TestData.AppliedApplication();

        Assert.Throws<DomainException>(() => app.ScheduleInterview((InterviewType)99, TestData.InterviewAt));
    }

    [Fact]
    public void RescheduleInterview_UpdatesTime()
    {
        var app = TestData.InterviewingApplication();
        var interview = app.Interviews.Single();
        var newTime = TestData.InterviewAt.AddDays(2);

        app.RescheduleInterview(interview.Id, newTime);

        Assert.Equal(newTime, interview.ScheduledAtUtc);
    }

    [Fact]
    public void RescheduleInterview_AfterOutcomeRecorded_Throws()
    {
        var app = TestData.InterviewingApplication();
        var interview = app.Interviews.Single();
        app.RecordInterviewOutcome(interview.Id, InterviewOutcome.Passed);

        Assert.Throws<DomainException>(() => app.RescheduleInterview(interview.Id, TestData.InterviewAt.AddDays(1)));
    }

    [Fact]
    public void RescheduleInterview_UnknownId_Throws()
    {
        var app = TestData.InterviewingApplication();

        Assert.Throws<DomainException>(() => app.RescheduleInterview(Guid.NewGuid(), TestData.InterviewAt));
    }

    [Theory]
    [InlineData(InterviewOutcome.Passed)]
    [InlineData(InterviewOutcome.Failed)]
    [InlineData(InterviewOutcome.Cancelled)]
    public void RecordInterviewOutcome_SetsOutcomeAndNotes(InterviewOutcome outcome)
    {
        var app = TestData.InterviewingApplication();
        var interview = app.Interviews.Single();

        app.RecordInterviewOutcome(interview.Id, outcome, "Went well");

        Assert.Equal(outcome, interview.Outcome);
        Assert.Equal("Went well", interview.Notes);
        Assert.False(interview.IsPending);
    }

    [Fact]
    public void RecordInterviewOutcome_Pending_Throws()
    {
        var app = TestData.InterviewingApplication();

        Assert.Throws<DomainException>(() =>
            app.RecordInterviewOutcome(app.Interviews.Single().Id, InterviewOutcome.Pending));
    }

    [Fact]
    public void RecordInterviewOutcome_Twice_Throws()
    {
        var app = TestData.InterviewingApplication();
        var id = app.Interviews.Single().Id;
        app.RecordInterviewOutcome(id, InterviewOutcome.Passed);

        Assert.Throws<DomainException>(() => app.RecordInterviewOutcome(id, InterviewOutcome.Failed));
    }
}
