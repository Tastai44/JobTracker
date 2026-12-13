using FluentValidation;
using JobTracker.Domain.Entities;

namespace JobTracker.Application.Notes;

public sealed class ApplicationNoteRequestValidator : AbstractValidator<ApplicationNoteRequest>
{
    public ApplicationNoteRequestValidator()
    {
        RuleFor(x => x.Content).NotEmpty().MaximumLength(ApplicationNote.ContentMaxLength);
    }
}
