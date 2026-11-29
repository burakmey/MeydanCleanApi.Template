using MeydanCleanApi.Template.Application.Abstractions.Auth;
using MeydanCleanApi.Template.Application.Abstractions.Repositories;
using MeydanCleanApi.Template.Domain.Exceptions;
using MeydanCleanApi.Template.Persistence.Contexts;
using MeydanCleanApi.Template.Persistence.Repositories;
using MeydanCleanApi.Template.Persistence.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MeydanCleanApi.Template.Persistence;

/// <summary>
/// Extension methods for registering EF Core DbContext, Repositories, UnitOfWork, and Identity with ASP.NET Core DI.
/// </summary>
public static class ServiceRegistration
{
    /// <summary>
    /// Adds Persistence layer services, DbContext, ASP.NET Core Identity, generic repositories, and Unit of Work to DI.
    /// </summary>
    /// <param name="services">The service collection instance.</param>
    /// <param name="configuration">The application configuration instance.</param>
    /// <returns>The service collection instance for method chaining.</returns>
    public static IServiceCollection AddPersistenceServices(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw ConfigurationMissingException.ForSection("ConnectionStrings", "DefaultConnection");
        }

        // 1. Configure EF Core DbContext with PostgreSQL
        services.AddDbContext<ApplicationDbContext>(options =>
        {
            options.UseNpgsql(connectionString, b =>
            {
                b.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);

                // Retries short-lived network problems instead of failing the request. Managed
                // PostgreSQL services drop idle connections routinely, so this matters in production.
                b.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
            });
        });

        // 2. Configure ASP.NET Core Identity
        services.AddIdentityCore<AppUser>(options =>
        {
            // Length does more for a password than any mix of character classes, so the minimum
            // is where the strength comes from. Eight is the floor OWASP recommends; raise it
            // rather than adding more composition rules if a project needs stronger passwords.
            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = false;

            // Spelled out rather than left to Identity's defaults, because login depends on them:
            // AuthService records each wrong password and refuses a locked account. Five tries
            // then a fifteen-minute wait makes guessing slow without locking a real user out for
            // long, and the auth rate limit already caps attempts per client on top of this.
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

            options.User.RequireUniqueEmail = true;
        })
        .AddRoles<AppRole>()
        .AddEntityFrameworkStores<ApplicationDbContext>();

        // 3. Register Repositories and Unit of Work
        services.AddScoped(typeof(IReadRepository<,>), typeof(ReadRepository<,>));
        services.AddScoped(typeof(IWriteRepository<,>), typeof(WriteRepository<,>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // 4. Register persistence-backed application services
        // Session storage lives here rather than in Infrastructure because it needs the DbContext.
        services.AddScoped<IUserSessionService, UserSessionService>();

        return services;
    }
}
