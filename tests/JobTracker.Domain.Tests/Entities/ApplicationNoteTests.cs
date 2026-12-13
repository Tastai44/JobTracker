using JobTracker.Domain.Common;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;

namespace JobTracker.Domain.Tests.Entities;

public class ApplicationNoteTests
{
    [Fact]
    public void AddNote_TrimsContentAndTouchesApplication()
    {
        var app = TestData.NewApplication();

        var note = app.AddNote("  Called the recruiter  ");

        Assert.Same(note, Assert.Single(app.NoteLog));
        Assert.Equal("Called the recruiter", note.Content);
        Assert.Equal(app.Id, note.JobApplicationId);
        Assert.Null(note.UpdatedAtUtc);
        Assert.NotNull(app.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddNote_WithoutContent_Throws(string? content)
    {
        var app = TestData.NewApplication();

        Assert.Throws<DomainException>(() => app.AddNote(content!));
    }

    [Fact]
    public void AddNote_TooLong_Throws()
    {
        var app = TestData.NewApplication();

        Assert.Throws<DomainException>(() => app.AddNote(new string('x', ApplicationNote.ContentMaxLength + 1)));
    }

    [Fact]
    public void Notes_CanBeManagedOnClosedApplications()
    {
        var app = TestData.InStatus(ApplicationStatus.Rejected);

        var note = app.AddNote("Feedback: needs more system design experience.");
        app.EditNote(note.Id, "Feedback: practise system design.");

        Assert.Equal("Feedback: practise system design.", note.Content);
        Assert.NotNull(note.UpdatedAtUtc);

        app.RemoveNote(note.Id);
        Assert.Empty(app.NoteLog);
    }

    [Fact]
    public void EditNote_UnknownId_Throws()
    {
        var app = TestData.NewApplication();

        Assert.Throws<DomainException>(() => app.EditNote(Guid.NewGuid(), "x"));
    }

    [Fact]
    public void RemoveNote_UnknownId_Throws()
    {
        var app = TestData.NewApplication();

        Assert.Throws<DomainException>(() => app.RemoveNote(Guid.NewGuid()));
    }
}
