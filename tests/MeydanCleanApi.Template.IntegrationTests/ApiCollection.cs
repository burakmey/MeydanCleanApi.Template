namespace MeydanCleanApi.Template.IntegrationTests;

/// <summary>
/// Shares one API host, and one database container, across every integration test.
/// </summary>
/// <remarks>
/// Starting a container per test class would add about ten seconds each time and give no extra
/// isolation worth having: these tests read seeded data or create rows of their own, so they do not
/// collide.
/// </remarks>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    /// <summary>Name every integration test class refers to in its Collection attribute.</summary>
    public const string Name = "api";
}
