using MeydanCleanApi.Template.Domain.Enums;
using MeydanCleanApi.Template.Infrastructure;
using MeydanCleanApi.Template.Infrastructure.Options.Authentication;
using MeydanCleanApi.Template.Infrastructure.Options.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace MeydanCleanApi.Template.Tests.Infrastructure;

/// <summary>
/// Covers the settings Infrastructure refuses to start without. Each of these would otherwise fail
/// much later, on the first request that happened to need it, with an error pointing nowhere useful.
/// </summary>
public sealed class StartupOptionsValidationTests
{
    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddInfrastructureServices(configuration).BuildServiceProvider();
    }

    [Fact]
    public void WithNoStorageProviderConfigured_UploadsGoToLocalDisk()
    {
        using var provider = BuildProvider(new Dictionary<string, string?>());

        Assert.Equal(FileStorageType.Local, provider.GetRequiredService<IOptions<StorageOptions>>().Value.DefaultProvider);
    }

    [Theory]
    [InlineData("Local", FileStorageType.Local)]
    [InlineData("Supabase", FileStorageType.Supabase)]
    public void ARegisteredProvider_IsAccepted(string configured, FileStorageType expected)
    {
        using var provider = BuildProvider(new Dictionary<string, string?> { ["Storage:DefaultProvider"] = configured });

        Assert.Equal(expected, provider.GetRequiredService<IOptions<StorageOptions>>().Value.DefaultProvider);
    }

    [Theory]
    [InlineData("AWS")]
    [InlineData("Azure")]
    public void AProviderWithNoImplementation_IsRefused(string configured)
    {
        // The enum names these, but nothing implements them. Refusing here is what turns a failed
        // first upload in production into a clear error at boot.
        using var provider = BuildProvider(new Dictionary<string, string?> { ["Storage:DefaultProvider"] = configured });

        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<StorageOptions>>().Value);

        Assert.Contains(StorageOptions.ValidationMessage, exception.Failures);
    }

    [Fact]
    public void WithoutACookiePath_TheRefreshCookieIsRefused()
    {
        // The Web API sets this from its auth route. A host that forgets would otherwise issue a
        // cookie scoped to no path, which the browser sends back to nothing.
        using var provider = BuildProvider(new Dictionary<string, string?>());

        Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<RefreshTokenCookieOptions>>().Value);
    }
}
