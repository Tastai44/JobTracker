using FluentValidation;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;

namespace JobTracker.Application.Interviews;

public sealed class ScheduleInterviewRequestValidator : AbstractValidator<ScheduleInterviewRequest>
{
    public ScheduleInterviewRequestValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.ScheduledAtUtc).NotEmpty();
        RuleFor(x => x.Location).MaximumLength(Interview.LocationMaxLength);
        RuleFor(x => x.Notes).MaximumLength(Interview.NotesMaxLength);
    }
}

public sealed class UpdateInterviewRequestValidator : AbstractValidator<UpdateInterviewRequest>
{
    public UpdateInterviewRequestValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.ScheduledAtUtc).NotEmpty();
        RuleFor(x => x.Location).MaximumLength(Interview.LocationMaxLength);
        RuleFor(x => x.Notes).MaximumLength(Interview.NotesMaxLength);
    }
}

public sealed class RecordInterviewOutcomeRequestValidator : AbstractValidator<RecordInterviewOutcomeRequest>
{
    public RecordInterviewOutcomeRequestValidator()
    {
        RuleFor(x => x.Outcome).IsInEnum()
            .NotEqual(InterviewOutcome.Pending).WithMessage("'Outcome' must be Passed, Failed or Cancelled.");
        RuleFor(x => x.Notes).MaximumLength(Interview.NotesMaxLength);
    }
}
