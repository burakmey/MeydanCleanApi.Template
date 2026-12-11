using MeydanCleanApi.Template.Persistence.Contexts;
using MeydanCleanApi.Template.Persistence.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration.Json;
using MeydanCleanApi.Template.WebApi;
using Testcontainers.PostgreSql;

namespace MeydanCleanApi.Template.IntegrationTests;

/// <summary>
/// Hosts the real API in memory, against a throwaway PostgreSQL container.
/// </summary>
/// <remarks>
/// <para>
/// A real database rather than an in-memory provider, on purpose. Every storage defect this template
/// has had was specific to PostgreSQL or to Npgsql: a column mapped to a pseudo-type the server
/// rejects, a case sensitive LIKE, a data directory that moved between major versions. An in-memory
/// provider reports all of those as passing.
/// </para>
/// <para>
/// Nothing is stubbed. Startup runs as it does in production: it checks the connection, applies the
/// migrations and seeds the lookup tables, so a test that gets a response has proven that whole path
/// works.
/// </para>
/// </remarks>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>Password of the administrator the seeder creates for these tests.</summary>
    public const string AdminPassword = "Adm1n!Integration_2026";

    /// <summary>Email of the administrator the seeder creates for these tests.</summary>
    public const string AdminEmail = "admin@integration.test";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("meydanclean_tests")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    /// <summary>
    /// Starts the database container before any test runs.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the Persistence project carries no migrations, so there is no schema to test
    /// against.
    /// </exception>
    /// <remarks>
    /// The migration check is here because a project created from this template starts with none: the
    /// template leaves them out deliberately, since migrations have to come from the new project's own
    /// model rather than be inherited. Without the check, every test in this project would fail with
    /// "relation does not exist", which says nothing about what to do next.
    /// </remarks>
    public async ValueTask InitializeAsync()
    {
        if (!MigrationsExist())
        {
            throw new InvalidOperationException(
                "These tests run against a real schema, and the Persistence project has no migrations yet. "
                + "Create the first one, then run them again:\n"
                + "  dotnet ef migrations add InitialCreate "
                + "--project src/<YourProject>.Persistence --startup-project src/<YourProject>.WebApi");
        }

        await _database.StartAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Stops the container and releases the host.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    // Read off the Persistence assembly rather than off the file system, so it holds wherever the
    // tests run from and whatever the project is called.
    private static bool MigrationsExist()
        => typeof(ApplicationDbContext).Assembly
            .GetTypes()
            .Any(type => typeof(Migration).IsAssignableFrom(type) && !type.IsAbstract);

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Development so Swagger and the sample seeder behave as they do on a developer machine.
        builder.UseEnvironment("Development");

        // Development also loads this machine's user-secrets. A developer's own Supabase, Google or seed
        // settings would then reach the tests (and call real services), so that source is taken out.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            var userSecrets = config.Sources
                .OfType<JsonConfigurationSource>()
                .Where(source => source.Path == "secrets.json")
                .ToList();

            foreach (var source in userSecrets)
            {
                config.Sources.Remove(source);
            }
        });

        // These arrive the way they do in Docker and in production: as configuration, overriding
        // whatever appsettings carries. The signing keys are throwaway values for this process only.
        builder.UseSetting(DatabaseOptions.ConfigurationKey, _database.GetConnectionString());
        builder.UseSetting("Tokens:Jwt:JwtSecurityKey", "integration-tests-jwt-signing-key-32-chars-min");
        builder.UseSetting("Tokens:Jwt:RefreshSecurityKey", "integration-tests-refresh-signing-key-32-chars");
        builder.UseSetting("Storage:Local:SigningKey", "integration-tests-storage-signing-key-32-chars");
        builder.UseSetting("SeedData:SuperAdminEmail", AdminEmail);
        builder.UseSetting("SeedData:SuperAdminPassword", AdminPassword);

        // The auth endpoints allow ten attempts a minute per client, and every test here arrives from
        // the same one. That limit is worth keeping and worth testing, so RateLimitingTests asserts it
        // with a host of its own while the rest of the suite raises it out of the way.
        builder.UseSetting("RateLimiting:AuthPermitLimit", "1000");
        builder.UseSetting("RateLimiting:GlobalPermitLimit", "10000");

        // Uploads go to a directory of this run's own, so one run cannot read another's files and
        // the machine is left as it was found.
        builder.UseSetting(
            "Storage:Local:RootDirectory",
            Path.Combine(Path.GetTempPath(), $"meydanclean-tests-{Guid.NewGuid():N}"));
    }
}
