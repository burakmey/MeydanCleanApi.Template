using System.Reflection;
using MeydanCleanApi.Template.Domain.Entities.Files;
using NetArchTest.Rules;

namespace MeydanCleanApi.Template.ArchitectureTests;

// The dependency rule this template is built on: references point inward only.
//
//   WebApi -> Infrastructure, Persistence -> Application -> Domain
//
// Every README states it, and until now nothing checked it. A project reference added the wrong way
// round compiles perfectly well and is only noticed when someone reads the file, so it is asserted
// here instead.
public sealed class LayerDependencyTests
{
    private const string Domain = "MeydanCleanApi.Template.Domain";
    private const string Application = "MeydanCleanApi.Template.Application";
    private const string Infrastructure = "MeydanCleanApi.Template.Infrastructure";
    private const string Persistence = "MeydanCleanApi.Template.Persistence";
    private const string WebApi = "MeydanCleanApi.Template.WebApi";

    [Fact]
    public void Domain_DependsOnNoOtherLayer()
    {
        AssertNoDependency(Domain, Application, Infrastructure, Persistence, WebApi);
    }

    [Fact]
    public void Application_DependsOnNothingOutsideDomain()
    {
        AssertNoDependency(Application, Infrastructure, Persistence, WebApi);
    }

    [Fact]
    public void Infrastructure_DependsOnNeitherPersistenceNorWebApi()
    {
        AssertNoDependency(Infrastructure, Persistence, WebApi);
    }

    [Fact]
    public void Persistence_DependsOnNeitherInfrastructureNorWebApi()
    {
        AssertNoDependency(Persistence, Infrastructure, WebApi);
    }

    // The Infrastructure README promises this outright: anything needing a DbContext belongs in
    // Persistence, which is why IUserSessionService is implemented there and not beside the other
    // services. Letting EF Core in here is how that separation quietly disappears.
    [Fact]
    public void Infrastructure_DoesNotUseEntityFramework()
    {
        var result = Types.InAssembly(AssemblyOf(Infrastructure))
            .Should()
            .NotHaveDependencyOnAny("Microsoft.EntityFrameworkCore")
            .GetResult();

        AssertPassed(result, $"{Infrastructure} must not reference Entity Framework");
    }

    // Domain is plain C#. An allow list rather than a deny list, so a package added here fails by
    // name instead of slipping through because nobody thought to forbid it.
    [Fact]
    public void Domain_DependsOnlyOnTheBaseLibraryAndIdentity()
    {
        var result = Types.InAssembly(AssemblyOf(Domain))
            .Should()
            .OnlyHaveDependencyOn(
                "System",
                Domain,
                // AppUser and AppRole derive from the ASP.NET Core Identity base classes. That is the
                // one exception the Domain README names, and it is spelled out here for the same
                // reason: anything else new has to be argued for.
                "Microsoft.AspNetCore.Identity",
                "Microsoft.Extensions.Identity")
            .GetResult();

        AssertPassed(result, $"{Domain} may depend only on the base library and ASP.NET Core Identity");
    }

    private static Assembly AssemblyOf(string layer) => layer switch
    {
        Domain => typeof(FileEntity).Assembly,
        Application => typeof(Application.Abstractions.Messaging.IMediator).Assembly,
        Infrastructure => typeof(Infrastructure.Services.Clock.DateTimeService).Assembly,
        Persistence => typeof(Persistence.Contexts.ApplicationDbContext).Assembly,
        WebApi => typeof(WebApi.ServiceRegistration).Assembly,
        _ => throw new ArgumentOutOfRangeException(nameof(layer), layer, "Unknown layer.")
    };

    /// <summary>
    /// Asserts that the first layer references none of the others.
    /// </summary>
    private static void AssertNoDependency(string layer, params string[] forbidden)
    {
        var result = Types.InAssembly(AssemblyOf(layer))
            .Should()
            .NotHaveDependencyOnAny(forbidden)
            .GetResult();

        AssertPassed(result, $"{layer} must not depend on {string.Join(", ", forbidden)}");
    }

    /// <summary>
    /// Fails with the offending type names, which is the first thing anyone reading the failure wants.
    /// </summary>
    private static void AssertPassed(NetArchTest.Rules.TestResult result, string because)
    {
        var offenders = result.FailingTypes?.Select(type => $"{type.FullName}: {type.Explanation}") ?? [];

        result.IsSuccessful.ShouldBeTrue(
            $"{because}{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }
}
