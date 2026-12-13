namespace JobTracker.Application.Notes;

/// <summary>A timestamped entry in an application's note log.</summary>
public sealed record ApplicationNoteDto(Guid Id, string Content, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc);

/// <summary>Body for adding or editing a note. Notes can be managed on closed applications too.</summary>
public sealed record ApplicationNoteRequest(string Content);
