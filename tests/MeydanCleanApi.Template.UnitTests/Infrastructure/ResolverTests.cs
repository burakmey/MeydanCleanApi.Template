using MeydanCleanApi.Template.Application.Abstractions.Auth;
using MeydanCleanApi.Template.Application.Abstractions.Storage;
using MeydanCleanApi.Template.Application.Common.Models.Auth;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Domain.Enums;
using MeydanCleanApi.Template.Domain.Exceptions;
using MeydanCleanApi.Template.Infrastructure.Services.Resolvers;

namespace MeydanCleanApi.Template.UnitTests.Infrastructure;

/// <summary>
/// Covers the two lookups that turn an enum value into the service that handles it.
/// </summary>
/// <remarks>
/// Both are the point where a configuration gap becomes visible. Picking the wrong provider would
/// mean verifying a token against the wrong issuer, or writing a file to the wrong place, so what
/// matters most is that an unknown value fails loudly instead of falling back to whichever
/// implementation happens to be registered first.
/// </remarks>
public sealed class ResolverTests
{
    [Fact]
    public void AStorageTypeThatIsRegistered_ResolvesToItsOwnProvider()
    {
        var resolver = new FileStorageHandlerResolver(
            [new StubStorage(FileStorageType.Local), new StubStorage(FileStorageType.Supabase)]);

        resolver.Resolve(FileStorageType.Local).FileStorageType.ShouldBe(FileStorageType.Local);
        resolver.Resolve(FileStorageType.Supabase).FileStorageType.ShouldBe(FileStorageType.Supabase);
    }

    // The common way to reach this: a deployment sets the provider to one whose options were never
    // filled in, so it was never registered. Naming the missing section is what makes that fixable.
    [Fact]
    public void AStorageTypeThatIsNotRegistered_SaysWhichSectionIsMissing()
    {
        var resolver = new FileStorageHandlerResolver([new StubStorage(FileStorageType.Local)]);

        var exception = Should.Throw<ConfigurationMissingException>(
            () => resolver.Resolve(FileStorageType.Supabase));

        exception.Error.Code.ShouldBe(ErrorCodes.ConfigurationMissing);

        // The section name travels in Args, not in the message: the message is the code, which is
        // what the client sees, while Args is what fills in the localized text and the log line.
        exception.Error.Args.ShouldContain("Storage:Supabase");
    }

    [Fact]
    public void AVerifierThatIsRegistered_ResolvesToItsOwnProvider()
    {
        var resolver = new ExternalAuthVerifierResolver([new StubVerifier(AuthProviderType.Google)]);

        resolver.Resolve(AuthProviderType.Google).AuthProvider.ShouldBe(AuthProviderType.Google);
    }

    // Local is a real provider, but it is the email and password path. Asking for a verifier for it
    // means asking an external issuer to vouch for a password it has never seen, so it is refused
    // even though the value itself is valid.
    [Fact]
    public void TheLocalProvider_HasNoVerifier()
    {
        var resolver = new ExternalAuthVerifierResolver([new StubVerifier(AuthProviderType.Google)]);

        var exception = Should.Throw<ConflictException>(() => resolver.Resolve(AuthProviderType.Local));

        exception.Message.ShouldBe(ErrorCodes.ExternalAuthProviderNotSupported);
    }

    [Fact]
    public void AVerifierThatIsNotRegistered_IsRefusedTheSameWay()
    {
        var resolver = new ExternalAuthVerifierResolver([new StubVerifier(AuthProviderType.Google)]);

        var exception = Should.Throw<ConflictException>(() => resolver.Resolve((AuthProviderType)999));

        exception.Message.ShouldBe(ErrorCodes.ExternalAuthProviderNotSupported);
    }

    // Two providers claiming the same value is a registration mistake, and the dictionary the
    // resolver builds refuses it at construction. Pinned down because the alternative — silently
    // keeping one of them — would route real traffic to whichever one won.
    [Fact]
    public void TwoProvidersClaimingTheSameValue_AreRefusedUpFront()
    {
        Should.Throw<ArgumentException>(
            () => new FileStorageHandlerResolver([new StubStorage(FileStorageType.Local), new StubStorage(FileStorageType.Local)]));

        Should.Throw<ArgumentException>(
            () => new ExternalAuthVerifierResolver([new StubVerifier(AuthProviderType.Google), new StubVerifier(AuthProviderType.Google)]));
    }

    private sealed class StubStorage(FileStorageType storageType) : IFileStorageService
    {
        public FileStorageType FileStorageType => storageType;

        public Task<string> CreatePresignedUploadUrlAsync(string path, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<string> CreatePresignedDownloadUrlAsync(string path, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> ExistsAsync(string path, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task DeleteAsync(string path, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    private sealed class StubVerifier(AuthProviderType authProvider) : IExternalAuthVerifier
    {
        public AuthProviderType AuthProvider => authProvider;

        public Task<ExternalUserModel> VerifyIdTokenAsync(string idToken, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
