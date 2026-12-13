using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.Interviews;
using JobTracker.Application.Tests.Support;
using JobTracker.Domain.Common;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Tests.Services;

public class InterviewServiceTests : ServiceTestBase
{
    private static readonly DateTime Tomorrow = Now.UtcDateTime.AddDays(1);

    private async Task<Guid> CreateAppliedApplicationAsync() =>
        (await CreateApplicationAsync((await CreateCompanyAsync()).Id, appliedOn: Today.AddDays(-5))).Id;

    [Fact]
    public async Task Schedule_FirstInterview_MovesApplicationToInterviewing()
    {
        var applicationId = await CreateAppliedApplicationAsync();

        var interview = await Interviews().ScheduleAsync(applicationId,
            new ScheduleInterviewRequest(InterviewType.PhoneScreen, Tomorrow, " Zoom ", "Recruiter"));

        Assert.Equal("Zoom", interview.Location);
        Assert.Equal(InterviewOutcome.Pending, interview.Outcome);
        Assert.Equal(interview, await Interviews().GetAsync(applicationId, interview.Id));
        var application = await Applications().GetAsync(applicationId);
        Assert.Equal(ApplicationStatus.Interviewing, application.Status);
        Assert.Equal("First interview scheduled.", application.StatusHistory[^1].Note);
    }

    [Fact]
    public async Task Schedule_OnWishlistApplication_ThrowsConflict()
    {
        var application = await CreateApplicationAsync((await CreateCompanyAsync()).Id);

        await Assert.ThrowsAsync<BusinessConflictException>(() =>
            Interviews().ScheduleAsync(application.Id, new ScheduleInterviewRequest(InterviewType.Video, Tomorrow)));
    }

    [Fact]
    public async Task Schedule_Clash_ThrowsConflict_AndSavesNothing()
    {
        var applicationId = await CreateAppliedApplicationAsync();
        await Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest(InterviewType.Video, Tomorrow));

        await Assert.ThrowsAsync<BusinessConflictException>(() =>
            Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest(InterviewType.Panel, Tomorrow.AddSeconds(20))));

        Assert.Single(await Interviews().ListAsync(applicationId));
    }

    [Fact]
    public async Task Schedule_InvalidRequest_ThrowsValidationException()
    {
        var applicationId = await CreateAppliedApplicationAsync();

        await Assert.ThrowsAsync<ValidationException>(() =>
            Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest((InterviewType)42, default)));
    }

    [Fact]
    public async Task UpdateRecordOutcomeAndDelete()
    {
        var applicationId = await CreateAppliedApplicationAsync();
        var first = await Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest(InterviewType.Video, Tomorrow));
        var second = await Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest(InterviewType.Final, Tomorrow.AddDays(3)));

        var updated = await Interviews().UpdateAsync(applicationId, first.Id,
            new UpdateInterviewRequest(InterviewType.Technical, Tomorrow.AddHours(1), "Office", "Bring laptop"));
        Assert.Equal((InterviewType.Technical, "Office"), (updated.Type, updated.Location));

        var passed = await Interviews().RecordOutcomeAsync(applicationId, first.Id,
            new RecordInterviewOutcomeRequest(InterviewOutcome.Passed));
        Assert.Equal(InterviewOutcome.Passed, passed.Outcome);
        Assert.Equal("Bring laptop", passed.Notes); // null notes keep the existing ones

        await Assert.ThrowsAsync<BusinessConflictException>(() => Interviews().RecordOutcomeAsync(applicationId, first.Id,
            new RecordInterviewOutcomeRequest(InterviewOutcome.Failed)));

        await Interviews().DeleteAsync(applicationId, second.Id);
        Assert.Equal([first.Id], (await Interviews().ListAsync(applicationId)).Select(i => i.Id));
    }

    [Fact]
    public async Task UnknownInterviewOrApplication_IsNotFound()
    {
        var applicationId = await CreateAppliedApplicationAsync();
        var unknown = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() => Interviews().ListAsync(unknown));
        await Assert.ThrowsAsync<NotFoundException>(() => Interviews().GetAsync(applicationId, unknown));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            Interviews().UpdateAsync(applicationId, unknown, new UpdateInterviewRequest(InterviewType.Video, Tomorrow)));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            Interviews().RecordOutcomeAsync(applicationId, unknown, new RecordInterviewOutcomeRequest(InterviewOutcome.Passed)));
        await Assert.ThrowsAsync<NotFoundException>(() => Interviews().DeleteAsync(applicationId, unknown));
    }

    [Fact]
    public async Task AnotherUsersInterview_IsNotFound()
    {
        var applicationId = await CreateAppliedApplicationAsync();
        var interview = await Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest(InterviewType.Video, Tomorrow));
        CurrentUserId = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() => Interviews().GetAsync(applicationId, interview.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => Interviews().DeleteAsync(applicationId, interview.Id));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            Interviews().ScheduleAsync(applicationId, new ScheduleInterviewRequest(InterviewType.Video, Tomorrow.AddDays(1))));
    }
}
