using FluentValidation;
using MeydanCleanApi.Template.Application.Features.Auth.Commands.ExternalLogin;
using MeydanCleanApi.Template.Application.Features.Auth.Commands.Login;
using MeydanCleanApi.Template.Application.Features.Auth.Commands.RefreshToken;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Domain.Enums;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// The rules in front of the three sign-in paths.
/// </summary>
/// <remarks>
/// Everything these see arrives from an anonymous caller, so each rule is the first thing standing
/// between the internet and the account store.
/// </remarks>
public sealed class AuthValidatorTests
{
    private readonly LoginCommandValidator _login = new();
    private readonly ExternalLoginCommandValidator _externalLogin = new();
    private readonly RefreshTokenCommandValidator _refresh = new();

    [Fact]
    public void AWellFormedLogin_Passes()
    {
        _login.Validate(new LoginCommand("user@example.com", "a-password")).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ALoginWithNoEmail_IsRefused(string email)
    {
        CodesFor(_login, new LoginCommand(email, "a-password")).ShouldContain(ValidationCodes.EmailRequired);
    }

    // Checked here rather than left to Identity, so a typo comes back as a field error instead of
    // "invalid email or password", which would send the caller looking for the wrong problem.
    //
    // Note what is NOT here: "user@intranet" with no dot is accepted, and deliberately so. An
    // address without a public suffix is valid, and refusing it would lock out anyone whose mail
    // lives on an internal host.
    [Theory]
    [InlineData("not-an-email")]
    [InlineData("two@@example.com")]
    [InlineData("@example.com")]
    public void ALoginWithAMalformedEmail_IsRefused(string email)
    {
        CodesFor(_login, new LoginCommand(email, "a-password")).ShouldContain(ValidationCodes.EmailInvalid);
    }

    [Fact]
    public void ALoginWithNoPassword_IsRefused()
    {
        CodesFor(_login, new LoginCommand("user@example.com", string.Empty))
            .ShouldContain(ValidationCodes.PasswordRequired);
    }

    [Fact]
    public void AGoogleSignIn_Passes()
    {
        _externalLogin.Validate(new ExternalLoginCommand(AuthProviderType.Google, "an-id-token")).IsValid.ShouldBeTrue();
    }

    // Local is a real provider, but it is the email and password path: accepting it here would mean
    // asking an external verifier to check a password it knows nothing about.
    [Fact]
    public void AnExternalSignInNamingTheLocalProvider_IsRefused()
    {
        CodesFor(_externalLogin, new ExternalLoginCommand(AuthProviderType.Local, "an-id-token"))
            .ShouldContain(ErrorCodes.ExternalAuthProviderNotSupported);
    }

    [Fact]
    public void AnExternalSignInNamingAProviderThatDoesNotExist_IsRefused()
    {
        CodesFor(_externalLogin, new ExternalLoginCommand((AuthProviderType)999, "an-id-token"))
            .ShouldContain(ErrorCodes.ExternalAuthProviderNotSupported);
    }

    [Fact]
    public void AnExternalSignInWithNoToken_IsRefused()
    {
        CodesFor(_externalLogin, new ExternalLoginCommand(AuthProviderType.Google, string.Empty))
            .ShouldContain(ErrorCodes.ExternalAuthTokenRequired);
    }

    // The refresh token arrives in a cookie, so a caller controls its length. The cap keeps an
    // oversized value from reaching the hash and the database lookup behind it.
    [Fact]
    public void ARefreshTokenLongerThanTheLimit_IsRefused()
    {
        var tooLong = new string('a', ValidationConstants.MaxTokenLength + 1);

        CodesFor(_refresh, new RefreshTokenCommand(tooLong)).ShouldContain(ErrorCodes.ExternalAuthTokenInvalid);
    }

    [Fact]
    public void ARefreshTokenAtTheLimit_Passes()
    {
        var atLimit = new string('a', ValidationConstants.MaxTokenLength);

        _refresh.Validate(new RefreshTokenCommand(atLimit)).IsValid.ShouldBeTrue();
    }

    // A missing cookie is not a validation failure: the handler answers it with "sign in again",
    // which is the message a client can act on.
    [Fact]
    public void ARefreshWithNoTokenAtAll_PassesValidation()
    {
        _refresh.Validate(new RefreshTokenCommand(null!)).IsValid.ShouldBeTrue();
    }

    private static string[] CodesFor<T>(AbstractValidator<T> validator, T request)
        => [.. validator.Validate(request).Errors.Select(error => error.ErrorMessage)];
}
