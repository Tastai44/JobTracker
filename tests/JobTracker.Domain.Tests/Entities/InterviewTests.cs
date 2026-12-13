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

        Assert.Throws<BusinessConflictException>(() => app.ScheduleInterview(InterviewType.Video, DateTime.UtcNow.AddDays(1)));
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

        Assert.Throws<BusinessConflictException>(() => app.RescheduleInterview(interview.Id, TestData.InterviewAt.AddDays(1)));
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

        Assert.Throws<BusinessConflictException>(() => app.RecordInterviewOutcome(id, InterviewOutcome.Failed));
    }

    [Fact]
    public void ScheduleInterview_InSameMinuteAsPendingOne_ThrowsConflict()
    {
        var app = TestData.InterviewingApplication();

        var ex = Assert.Throws<BusinessConflictException>(() =>
            app.ScheduleInterview(InterviewType.Technical, TestData.InterviewAt.AddSeconds(30)));

        Assert.Contains("already scheduled", ex.Message);
        Assert.Single(app.Interviews);
    }

    [Fact]
    public void ScheduleInterview_AtTimeOfFinishedInterview_IsAllowed()
    {
        var app = TestData.InterviewingApplication();
        app.RecordInterviewOutcome(app.Interviews.Single().Id, InterviewOutcome.Cancelled);

        app.ScheduleInterview(InterviewType.PhoneScreen, TestData.InterviewAt);

        Assert.Equal(2, app.Interviews.Count);
    }

    [Fact]
    public void ScheduleInterview_ComparesLocalTimesInUtc()
    {
        var app = TestData.InterviewingApplication();
        var sameInstantAsLocal = TestData.InterviewAt.ToLocalTime();

        Assert.Throws<BusinessConflictException>(() => app.ScheduleInterview(InterviewType.Video, sameInstantAsLocal));
    }

    [Fact]
    public void UpdateInterview_ReplacesDetails()
    {
        var app = TestData.InterviewingApplication();
        var interview = app.Interviews.Single();
        var newTime = TestData.InterviewAt.AddDays(1);

        app.UpdateInterview(interview.Id, InterviewType.Panel, newTime, " Office ", null);

        Assert.Equal(InterviewType.Panel, interview.Type);
        Assert.Equal(newTime, interview.ScheduledAtUtc);
        Assert.Equal("Office", interview.Location);
        Assert.Null(interview.Notes);
        Assert.NotNull(interview.UpdatedAtUtc);
    }

    [Fact]
    public void UpdateInterview_KeepingItsOwnTime_IsNotAClash()
    {
        var app = TestData.InterviewingApplication();
        var interview = app.Interviews.Single();

        app.UpdateInterview(interview.Id, InterviewType.Video, TestData.InterviewAt, null, "Moved to video");

        Assert.Equal(InterviewType.Video, interview.Type);
    }

    [Fact]
    public void UpdateInterview_ClashingWithAnother_ThrowsConflict()
    {
        var app = TestData.InterviewingApplication();
        var second = app.ScheduleInterview(InterviewType.Technical, TestData.InterviewAt.AddDays(3));

        Assert.Throws<BusinessConflictException>(() =>
            app.UpdateInterview(second.Id, InterviewType.Technical, TestData.InterviewAt, null, null));
    }

    [Fact]
    public void UpdateInterview_AfterOutcome_ThrowsConflict()
    {
        var app = TestData.InterviewingApplication();
        var interview = app.Interviews.Single();
        app.RecordInterviewOutcome(interview.Id, InterviewOutcome.Failed);

        Assert.Throws<BusinessConflictException>(() =>
            app.UpdateInterview(interview.Id, InterviewType.Video, TestData.InterviewAt, null, null));
    }

    [Fact]
    public void UpdateInterview_OnClosedApplication_ThrowsConflict()
    {
        var app = TestData.InterviewingApplication();
        var interview = app.Interviews.Single();
        app.ChangeStatus(ApplicationStatus.Rejected);

        Assert.Throws<BusinessConflictException>(() =>
            app.UpdateInterview(interview.Id, InterviewType.Video, TestData.InterviewAt, null, null));
    }

    [Fact]
    public void RemoveInterview_DeletesItAndKeepsStatus()
    {
        var app = TestData.InterviewingApplication();

        app.RemoveInterview(app.Interviews.Single().Id);

        Assert.Empty(app.Interviews);
        Assert.Equal(ApplicationStatus.Interviewing, app.Status);
    }

    [Fact]
    public void RemoveInterview_OnClosedApplication_ThrowsConflict()
    {
        var app = TestData.InterviewingApplication();
        app.ChangeStatus(ApplicationStatus.Withdrawn);

        Assert.Throws<BusinessConflictException>(() => app.RemoveInterview(app.Interviews.Single().Id));
    }

    [Fact]
    public void ClosingApplication_CancelsPendingInterviews()
    {
        var app = TestData.InterviewingApplication();

        app.ChangeStatus(ApplicationStatus.Rejected);

        Assert.Equal(InterviewOutcome.Cancelled, app.Interviews.Single().Outcome);
    }
}
