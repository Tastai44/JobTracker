using FluentValidation;
using JobTracker.Application.Common.Models;
using JobTracker.Application.Common.Validation;
using JobTracker.Domain.Entities;

namespace JobTracker.Application.Companies;

public sealed class CreateCompanyRequestValidator : AbstractValidator<CreateCompanyRequest>
{
    public CreateCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Company.NameMaxLength);
        RuleFor(x => x.Website).MaximumLength(Company.WebsiteMaxLength).HttpUrl();
        RuleFor(x => x.Industry).MaximumLength(Company.IndustryMaxLength);
        RuleFor(x => x.Location).MaximumLength(Company.LocationMaxLength);
        RuleFor(x => x.Notes).MaximumLength(Company.NotesMaxLength);
    }
}

public sealed class UpdateCompanyRequestValidator : AbstractValidator<UpdateCompanyRequest>
{
    public UpdateCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Company.NameMaxLength);
        RuleFor(x => x.Website).MaximumLength(Company.WebsiteMaxLength).HttpUrl();
        RuleFor(x => x.Industry).MaximumLength(Company.IndustryMaxLength);
        RuleFor(x => x.Location).MaximumLength(Company.LocationMaxLength);
        RuleFor(x => x.Notes).MaximumLength(Company.NotesMaxLength);
    }
}

public sealed class CompanyQueryValidator : AbstractValidator<CompanyQuery>
{
    public CompanyQueryValidator()
    {
        RuleFor(x => x.Search).MaximumLength(Company.NameMaxLength);
        RuleFor(x => x.Industry).MaximumLength(Company.IndustryMaxLength);
        RuleFor(x => x.Sort).IsInEnum();
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, Paging.MaxPageSize);
    }
}
