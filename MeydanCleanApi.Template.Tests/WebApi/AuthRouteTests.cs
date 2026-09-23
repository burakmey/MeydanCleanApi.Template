using System.Reflection;
using MeydanCleanApi.Template.WebApi.Controllers.Auth;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MeydanCleanApi.Template.Tests.WebApi;

/// <summary>
/// Covers the auth route, which doubles as the path the refresh token cookie is scoped to.
/// </summary>
public sealed class AuthRouteTests
{
    [Fact]
    public void TheAuthRouteIsLowercase()
    {
        // The regression this guards: the route used to come from [controller], which yields "Auth".
        // Browsers match cookie paths case-sensitively, so a client calling the route as documented
        // never sent the refresh cookie back, and every refresh failed.
        Assert.Equal(AuthController.RoutePrefix.ToLowerInvariant(), AuthController.RoutePrefix);
    }

    [Fact]
    public void TheControllerIsRoutedByTheConstantTheCookieIsScopedTo()
    {
        // Declared on the controller itself, so it replaces the inherited api/v1/[controller] route.
        var route = typeof(AuthController).GetCustomAttribute<RouteAttribute>(inherit: false);

        Assert.NotNull(route);
        Assert.Equal(AuthController.RoutePrefix, route!.Template);
    }
}
