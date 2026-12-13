using FluentValidation;
using JobTracker.Application.Auth;
using JobTracker.Application.Companies;
using JobTracker.Application.Dashboard;
using JobTracker.Application.Interviews;
using JobTracker.Application.JobApplications;
using JobTracker.Application.Notes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JobTracker.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<IJobApplicationService, JobApplicationService>();
        services.AddScoped<IInterviewService, InterviewService>();
        services.AddScoped<IApplicationNoteService, ApplicationNoteService>();
        services.AddScoped<IInterviewQueryService, InterviewQueryService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
