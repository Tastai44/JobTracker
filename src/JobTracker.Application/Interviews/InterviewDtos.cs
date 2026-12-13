using JobTracker.Domain.Enums;

namespace JobTracker.Application.Interviews;

// InterviewDto, returned by these endpoints, is shared with the application details (JobApplications namespace).

/// <summary>
/// Schedules an interview. Allowed while the application is Applied or Interviewing; the first one moves an Applied
/// application to Interviewing. Times without an offset are taken as UTC.
/// </summary>
public sealed record ScheduleInterviewRequest(
    InterviewType Type,
    DateTime ScheduledAtUtc,
    string? Location = null,
    string? Notes = null);

/// <summary>Replaces the details of a pending interview on an open application.</summary>
public sealed record UpdateInterviewRequest(
    InterviewType Type,
    DateTime ScheduledAtUtc,
    string? Location = null,
    string? Notes = null);

/// <summary>Records how a pending interview went. When <c>notes</c> is null the existing notes are kept.</summary>
public sealed record RecordInterviewOutcomeRequest(InterviewOutcome Outcome, string? Notes = null);
