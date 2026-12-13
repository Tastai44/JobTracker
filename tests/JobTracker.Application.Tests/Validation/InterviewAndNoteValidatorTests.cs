using JobTracker.Application.Interviews;
using JobTracker.Application.Notes;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Tests.Validation;

public class InterviewAndNoteValidatorTests
{
    private static readonly DateTime At = new(2026, 11, 10, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Schedule_ValidRequest_Passes()
    {
        var result = new ScheduleInterviewRequestValidator().Validate(
            new ScheduleInterviewRequest(InterviewType.Panel, At, "Office", "Bring portfolio"));

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void Schedule_InvalidRequest_ReportsEachField()
    {
        var result = new ScheduleInterviewRequestValidator().Validate(
            new ScheduleInterviewRequest((InterviewType)99, default, new string('x', 301), new string('x', 4001)));

        Assert.Equal(["Type", "ScheduledAtUtc", "Location", "Notes"], result.Errors.Select(e => e.PropertyName).Distinct());
    }

    [Fact]
    public void Update_MissingTime_Fails()
    {
        var result = new UpdateInterviewRequestValidator().Validate(new UpdateInterviewRequest(InterviewType.Video, default));

        Assert.Contains(result.Errors, e => e.PropertyName == "ScheduledAtUtc");
    }

    [Theory]
    [InlineData(InterviewOutcome.Passed, true)]
    [InlineData(InterviewOutcome.Failed, true)]
    [InlineData(InterviewOutcome.Cancelled, true)]
    [InlineData(InterviewOutcome.Pending, false)]
    [InlineData((InterviewOutcome)42, false)]
    public void Outcome_MustBeAFinalOutcome(InterviewOutcome outcome, bool valid)
    {
        var result = new RecordInterviewOutcomeRequestValidator().Validate(new RecordInterviewOutcomeRequest(outcome));

        Assert.Equal(valid, result.IsValid);
    }

    [Theory]
    [InlineData("Called back", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void Note_RequiresContent(string content, bool valid)
    {
        Assert.Equal(valid, new ApplicationNoteRequestValidator().Validate(new ApplicationNoteRequest(content)).IsValid);
    }

    [Fact]
    public void Note_TooLong_Fails()
    {
        Assert.False(new ApplicationNoteRequestValidator().Validate(new ApplicationNoteRequest(new string('x', 4001))).IsValid);
    }
}
