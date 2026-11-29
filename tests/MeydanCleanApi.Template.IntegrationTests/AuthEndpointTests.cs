using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MeydanCleanApi.Template.IntegrationTests;

/// <summary>
/// Sign-in over real HTTP, against a real database.
/// </summary>
/// <remarks>
/// These replace a sequence that used to be run by hand with curl after every change. Each one
/// exercises the whole stack: routing, model binding, the mediator pipeline, Identity, the database
/// and the error envelope.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class AuthEndpointTests(ApiFactory factory)
{
    // Cookie handling is off so each request carries exactly the cookie the test attaches. With it on,
    // the handler would store the rotated refresh token and quietly send that instead of the old one,
    // which is the very thing the rotation test is trying to catch.
    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { HandleCookies = false });

    [Fact]
    public async Task TheSeededAdministrator_CanSignIn()
    {
        var response = await SignInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAccessTokenAsync(response)).ShouldNotBeNullOrWhiteSpace();
    }

    // The refresh token never appears in the body: it travels in an HttpOnly cookie, which is the
    // whole point of putting it there. A response that carried both would undo that.
    [Fact]
    public async Task SigningIn_ReturnsTheRefreshTokenAsACookieAndNotInTheBody()
    {
        var response = await SignInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.ShouldNotContain("refreshToken");

        response.Headers.TryGetValues("Set-Cookie", out var cookies).ShouldBeTrue();
        var cookie = cookies!.Single(value => value.StartsWith("refreshToken=", StringComparison.Ordinal));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
    }

    // A wrong password and an unknown address must be indistinguishable, or the error itself tells
    // an attacker which addresses are registered.
    [Theory]
    [InlineData(ApiFactory.AdminEmail, "definitely-the-wrong-password")]
    [InlineData("nobody@integration.test", "definitely-the-wrong-password")]
    public async Task BadCredentials_AreRejectedWithTheSameAnswer(string email, string password)
    {
        var response = await SignInAsync(email, password);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        document.RootElement.GetProperty("errorCode").GetString().ShouldBe("ERR_INVALID_CREDENTIALS");
    }

    [Fact]
    public async Task AMissingEmailAndPassword_AreReportedPerField()
    {
        var response = await SignInAsync(string.Empty, string.Empty);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        document.RootElement.GetProperty("errorCode").GetString().ShouldBe("ERR_VALIDATION");
        document.RootElement.GetProperty("errors").TryGetProperty("Email", out _).ShouldBeTrue();
        document.RootElement.GetProperty("errors").TryGetProperty("Password", out _).ShouldBeTrue();
    }

    // The same failure in two languages. This is what the .resx files are for, and it is easy to
    // break by renaming a key, because nothing else reads them.
    [Theory]
    [InlineData("en-US", "Invalid email or password.")]
    [InlineData("tr-TR", "E-posta veya şifre hatalı.")]
    public async Task TheErrorMessage_FollowsTheRequestedLanguage(string culture, string expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email = ApiFactory.AdminEmail, password = "wrong" })
        };
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(culture));

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        document.RootElement.GetProperty("message").GetString().ShouldBe(expected);
    }

    // Rotation: issuing a new pair replaces the stored hash, so the token just used stops working.
    // A refresh token that survived its own use would make a stolen copy valid forever.
    [Fact]
    public async Task ARefreshToken_WorksOnceAndThenStopsWorking()
    {
        var signIn = await SignInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        var cookie = RefreshCookieOf(signIn);

        var first = await RefreshAsync(cookie);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);

        var second = await RefreshAsync(cookie);
        second.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var document = JsonDocument.Parse(
            await second.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        document.RootElement.GetProperty("errorCode").GetString().ShouldBe("ERR_SESSION_EXPIRED");
    }

    [Fact]
    public async Task RefreshingWithoutACookie_IsRejected()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private Task<HttpResponseMessage> SignInAsync(string email, string password)
        => _client.PostAsJsonAsync("/api/v1/auth/login", new { email, password }, TestContext.Current.CancellationToken);

    private Task<HttpResponseMessage> RefreshAsync(string refreshCookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add("Cookie", refreshCookie);
        return _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static string RefreshCookieOf(HttpResponseMessage response)
    {
        var header = response.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith("refreshToken=", StringComparison.Ordinal));

        // Only the name=value part travels back, not the attributes that followed it.
        return header.Split(';')[0];
    }

    private static async Task<string?> ReadAccessTokenAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return document.RootElement.GetProperty("data").GetProperty("token").GetProperty("accessToken").GetString();
    }
}
