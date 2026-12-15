using JobTracker.Application.Auth;
using JobTracker.Application.Common.Interfaces;
using JobTracker.Infrastructure.Identity;
using JobTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JobTracker.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "JobTrackerDb";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

        services.AddDbContext<ApplicationDbContext>(options => options
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                npgsql.EnableRetryOnFailure();
                // Aggregates load two child collections; split queries avoid a cartesian join.
                npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
            })
            .UseSnakeCaseNamingConvention());

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        services.AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>("database", tags: ["ready"]);

        services.AddIdentityServices(configuration);

        return services;
    }

    private static void AddIdentityServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Identity "core": user management and password hashing only. The API authenticates with JWT bearer tokens,
        // so none of Identity's cookie or sign-in UI services are registered.
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = AuthRules.PasswordMinLength;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer), "Jwt:Issuer is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Audience is required.")
            .Validate(o => System.Text.Encoding.UTF8.GetByteCount(o.SigningKey) >= JwtOptions.MinSigningKeyBytes,
                $"Jwt:SigningKey must be at least {JwtOptions.MinSigningKeyBytes} bytes. Set it with user secrets or the Jwt__SigningKey environment variable.")
            .Validate(o => o.AccessTokenLifetimeMinutes is >= 1 and <= 24 * 60,
                "Jwt:AccessTokenLifetimeMinutes must be between 1 and 1440.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddSingleton<IAccessTokenService, JwtAccessTokenService>();

        services.AddOptions<RefreshTokenOptions>()
            .Bind(configuration.GetSection(RefreshTokenOptions.SectionName))
            .Validate(o => o.LifetimeDays is >= 1 and <= 365, "RefreshToken:LifetimeDays must be between 1 and 365.")
            .Validate(o => o.ReuseGraceSeconds is >= 0 and <= 300, "RefreshToken:ReuseGraceSeconds must be between 0 and 300.")
            .ValidateOnStart();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
    }
}
