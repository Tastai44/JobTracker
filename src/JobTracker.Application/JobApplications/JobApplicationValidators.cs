using FluentValidation;
using JobTracker.Application.Common.Models;
using JobTracker.Application.Common.Validation;
using JobTracker.Domain.Entities;

namespace JobTracker.Application.JobApplications;

public sealed class SalaryDtoValidator : AbstractValidator<SalaryDto>
{
    public SalaryDtoValidator()
    {
        RuleFor(x => x.Min).NotNull().When(x => x.Max is null)
            .WithMessage("A salary range needs at least a minimum or a maximum.");
        RuleFor(x => x.Min).GreaterThanOrEqualTo(0).PrecisionScale(12, 2, ignoreTrailingZeros: true);
        RuleFor(x => x.Max).GreaterThanOrEqualTo(0).PrecisionScale(12, 2, ignoreTrailingZeros: true);
        RuleFor(x => x.Max).GreaterThanOrEqualTo(x => x.Min!.Value)
            .When(x => x.Min is not null && x.Max is not null)
            .WithMessage("'Max' must be greater than or equal to 'Min'.");
        RuleFor(x => x.Currency).NotEmpty().Matches("^[A-Za-z]{3}$")
            .WithMessage("'Currency' must be a 3-letter ISO code, e.g. AUD.");
    }
}

public sealed class CreateJobApplicationRequestValidator : AbstractValidator<CreateJobApplicationRequest>
{
    public CreateJobApplicationRequestValidator()
    {
        RuleFor(x => x.CompanyId).NotEmpty();
        RuleFor(x => x.JobTitle).NotEmpty().MaximumLength(JobApplication.JobTitleMaxLength);
        RuleFor(x => x.JobUrl).MaximumLength(2048).HttpUrl();
        RuleFor(x => x.Location).MaximumLength(JobApplication.LocationMaxLength);
        RuleFor(x => x.WorkMode).IsInEnum();
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.Salary!).SetValidator(new SalaryDtoValidator()).When(x => x.Salary is not null);
        RuleFor(x => x.Notes).MaximumLength(JobApplication.NotesMaxLength);
        RuleFor(x => x.AppliedOn)
            .LessThanOrEqualTo(_ => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
            .WithMessage("'Applied On' cannot be in the future.");
    }
}

public sealed class UpdateJobApplicationRequestValidator : AbstractValidator<UpdateJobApplicationRequest>
{
    public UpdateJobApplicationRequestValidator()
    {
        RuleFor(x => x.CompanyId).NotEmpty();
        RuleFor(x => x.JobTitle).NotEmpty().MaximumLength(JobApplication.JobTitleMaxLength);
        RuleFor(x => x.JobUrl).MaximumLength(2048).HttpUrl();
        RuleFor(x => x.Location).MaximumLength(JobApplication.LocationMaxLength);
        RuleFor(x => x.WorkMode).IsInEnum();
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.Salary!).SetValidator(new SalaryDtoValidator()).When(x => x.Salary is not null);
        RuleFor(x => x.Notes).MaximumLength(JobApplication.NotesMaxLength);
    }
}

public sealed class ChangeStatusRequestValidator : AbstractValidator<ChangeStatusRequest>
{
    public ChangeStatusRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(JobApplication.NotesMaxLength);
        RuleFor(x => x.AppliedOn)
            .LessThanOrEqualTo(_ => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
            .WithMessage("'Applied On' cannot be in the future.");
    }
}

public sealed class UpdateNotesRequestValidator : AbstractValidator<UpdateNotesRequest>
{
    public UpdateNotesRequestValidator()
    {
        RuleFor(x => x.Notes).MaximumLength(JobApplication.NotesMaxLength);
    }
}

public sealed class JobApplicationQueryValidator : AbstractValidator<JobApplicationQuery>
{
    public JobApplicationQueryValidator()
    {
        RuleForEach(x => x.Status).IsInEnum();
        RuleFor(x => x.WorkMode).IsInEnum();
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.AppliedTo).GreaterThanOrEqualTo(x => x.AppliedFrom!.Value)
            .When(x => x.AppliedFrom is not null && x.AppliedTo is not null)
            .WithMessage("'Applied To' must be on or after 'Applied From'.");
        RuleFor(x => x.Sort).IsInEnum();
        RuleFor(x => x.Search).MaximumLength(200);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, Paging.MaxPageSize);
    }
}
