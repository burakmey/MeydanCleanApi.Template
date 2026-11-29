using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace MeydanCleanApi.Template.IntegrationTests;

/// <summary>
/// The limit that slows down password guessing.
/// </summary>
/// <remarks>
/// Every other test raises this limit out of its way, so it is asserted here against a host with a
/// deliberately small allowance. <c>WithWebHostBuilder</c> produces that host from the shared
/// fixture, which keeps the one database container rather than starting a second.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class RateLimitingTests(ApiFactory factory)
{
    private const int AuthLimit = 3;

    private HttpClient CreateLimitedClient()
        => factory
            .WithWebHostBuilder(builder => builder.UseSetting(
                "RateLimiting:AuthPermitLimit",
                AuthLimit.ToString(CultureInfo.InvariantCulture)))
            .CreateClient();

    [Fact]
    public async Task AuthAttemptsBeyondTheLimit_AreRejectedWith429()
    {
        var client = CreateLimitedClient();

        // Spend the allowance. Wrong credentials on purpose: a rejected sign-in still counts.
        for (var attempt = 0; attempt < AuthLimit; attempt++)
        {
            (await SignInAsync(client)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await SignInAsync(client)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    // A 429 with an empty body would be the one error in this API a client could not read, so the
    // rejection carries the same envelope as every other failure, plus the header that says when to
    // come back.
    [Fact]
    public async Task ARejectedRequest_CarriesTheUsualEnvelopeAndRetryAfter()
    {
        var client = CreateLimitedClient();

        for (var attempt = 0; attempt < AuthLimit; attempt++)
        {
            await SignInAsync(client);
        }

        var blocked = await SignInAsync(client);

        blocked.Headers.TryGetValues("Retry-After", out var retryAfter).ShouldBeTrue();
        retryAfter!.Single().ShouldNotBeNullOrWhiteSpace();

        using var document = JsonDocument.Parse(
            await blocked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        document.RootElement.GetProperty("status").GetInt32().ShouldBe(429);
        document.RootElement.GetProperty("errorCode").GetString().ShouldBe("ERR_TOO_MANY_REQUESTS");
        document.RootElement.GetProperty("message").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client)
        => client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "nobody@integration.test", password = "whatever-is-wrong" },
            TestContext.Current.CancellationToken);
}
