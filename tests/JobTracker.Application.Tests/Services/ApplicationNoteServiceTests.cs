using FluentValidation;
using JobTracker.Application.Common.Exceptions;
using JobTracker.Application.JobApplications;
using JobTracker.Application.Notes;
using JobTracker.Application.Tests.Support;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Tests.Services;

public class ApplicationNoteServiceTests : ServiceTestBase
{
    private async Task<Guid> CreateApplicationIdAsync() => (await CreateApplicationAsync((await CreateCompanyAsync()).Id)).Id;

    [Fact]
    public async Task AddEditListAndDelete()
    {
        var applicationId = await CreateApplicationIdAsync();

        var first = await Notes().AddAsync(applicationId, new ApplicationNoteRequest("  First  "));
        var second = await Notes().AddAsync(applicationId, new ApplicationNoteRequest("Second"));
        Assert.Equal("First", first.Content);
        Assert.Equal([second.Id, first.Id], (await Notes().ListAsync(applicationId)).Select(n => n.Id)); // newest first

        var edited = await Notes().UpdateAsync(applicationId, first.Id, new ApplicationNoteRequest("First, edited"));
        Assert.Equal("First, edited", edited.Content);
        Assert.NotNull(edited.UpdatedAtUtc);

        await Notes().DeleteAsync(applicationId, first.Id);
        Assert.Equal([second.Id], (await Notes().ListAsync(applicationId)).Select(n => n.Id));
    }

    [Fact]
    public async Task Notes_WorkOnClosedApplications()
    {
        var applicationId = await CreateApplicationIdAsync();
        await Applications().ChangeStatusAsync(applicationId, new ChangeStatusRequest(ApplicationStatus.Withdrawn));

        var note = await Notes().AddAsync(applicationId, new ApplicationNoteRequest("After withdrawing"));

        Assert.Equal(note, await Notes().GetAsync(applicationId, note.Id));
    }

    [Fact]
    public async Task BlankContent_ThrowsValidationException()
    {
        var applicationId = await CreateApplicationIdAsync();

        await Assert.ThrowsAsync<ValidationException>(() => Notes().AddAsync(applicationId, new ApplicationNoteRequest(" ")));
    }

    [Fact]
    public async Task UnknownOrAnotherUsersNote_IsNotFound()
    {
        var applicationId = await CreateApplicationIdAsync();
        var note = await Notes().AddAsync(applicationId, new ApplicationNoteRequest("Mine"));

        await Assert.ThrowsAsync<NotFoundException>(() => Notes().GetAsync(applicationId, Guid.NewGuid()));
        await Assert.ThrowsAsync<NotFoundException>(() => Notes().DeleteAsync(applicationId, Guid.NewGuid()));

        CurrentUserId = Guid.NewGuid();
        await Assert.ThrowsAsync<NotFoundException>(() => Notes().ListAsync(applicationId));
        await Assert.ThrowsAsync<NotFoundException>(() => Notes().UpdateAsync(applicationId, note.Id, new ApplicationNoteRequest("Theirs")));
    }
}
