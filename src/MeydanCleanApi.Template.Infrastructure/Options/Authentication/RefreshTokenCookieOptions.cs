namespace MeydanCleanApi.Template.Infrastructure.Options.Authentication;

/// <summary>
/// Where the refresh token cookie is valid. Set by the Web API when it composes the application,
/// not read from configuration.
/// </summary>
/// <remarks>
/// The path has to match the route of the auth endpoints exactly, and only the Web API knows that
/// route. Keeping it here as a hardcoded string meant this layer knew the URL layout of the one
/// above it, and the two could drift apart with nothing to catch it.
/// </remarks>
public sealed class RefreshTokenCookieOptions
{
    /// <summary>
    /// Gets or sets the URL path the cookie is scoped to, for example <c>/api/v1/auth</c>.
    /// </summary>
    /// <remarks>
    /// Browsers compare cookie paths case-sensitively, so this must match the casing clients call
    /// the endpoints with, not merely a route ASP.NET Core happens to accept in any case.
    /// </remarks>
    public string Path { get; set; } = string.Empty;

    /// <summary>Message shown at startup when <see cref="Path"/> was never set.</summary>
    public const string ValidationMessage =
        "RefreshTokenCookieOptions.Path is not set. The Web API configures it from the auth route; " +
        "a host that uses the cookie service without it must set an absolute path such as /api/v1/auth.";

    /// <summary>Returns whether <paramref name="options"/> holds a usable absolute path.</summary>
    public static bool IsValid(RefreshTokenCookieOptions options)
        => options is not null && options.Path.StartsWith('/');
}
