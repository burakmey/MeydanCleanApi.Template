using System.Security.Claims;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Infrastructure.Common.Constants;
using MeydanCleanApi.Template.Infrastructure.Services.User;
using Microsoft.AspNetCore.Http;

namespace MeydanCleanApi.Template.UnitTests.Infrastructure;

/// <summary>
/// Covers how the identity is read back out of the request.
/// </summary>
/// <remarks>
/// Every permission check in the application asks this service who the caller is and what roles they
/// hold. A claim it fails to find reads as "not that user" or "not that role", which turns into a
/// wrong answer rather than an error: either a refusal to someone entitled, or — if a role goes
/// missing in the other direction — a check that passes for the wrong reason. So the shapes a real
/// token produces are pinned down here.
/// </remarks>
public sealed class CurrentUserServiceTests
{
    private static readonly Guid KnownUser = Guid.Parse("3f1a5c7e-9b24-4d8f-a0c6-5e71b2d4f806");

    // The short names are what this template's tokens actually carry, because MapInboundClaims is
    // switched off in the bearer setup. These are the ones that matter in practice.
    [Fact]
    public void TheShortClaimNames_AreRead()
    {
        var user = UserFrom(
            new Claim(JwtClaimTypes.Subject, KnownUser.ToString()),
            new Claim(JwtClaimTypes.Email, "someone@example.com"),
            new Claim(JwtClaimTypes.Role, RoleConstants.Admin));

        user.UserId.ShouldBe(KnownUser);
        user.Email.ShouldBe("someone@example.com");
        user.Roles.ShouldBe([RoleConstants.Admin]);
        user.IsAuthenticated.ShouldBeTrue();
    }

    // The long URI forms are the fallback, for a project that turns claim mapping back on. Without
    // them such a project would see every caller as anonymous, with no error to explain why.
    [Fact]
    public void TheLongClaimNames_AreReadToo()
    {
        var user = UserFrom(
            new Claim(ClaimTypes.NameIdentifier, KnownUser.ToString()),
            new Claim(ClaimTypes.Email, "someone@example.com"),
            new Claim(ClaimTypes.Role, RoleConstants.Customer));

        user.UserId.ShouldBe(KnownUser);
        user.Email.ShouldBe("someone@example.com");
        user.Roles.ShouldBe([RoleConstants.Customer]);
    }

    // Mapping on and off at the same time is the awkward case: the token carries both forms, so the
    // same role arrives twice. A duplicate would not break a role check, but it would show up in
    // anything that counts or lists roles.
    [Fact]
    public void ARolePresentInBothForms_IsReportedOnce()
    {
        var user = UserFrom(
            new Claim(JwtClaimTypes.Role, RoleConstants.Admin),
            new Claim(ClaimTypes.Role, RoleConstants.Admin));

        user.Roles.ShouldBe([RoleConstants.Admin]);
    }

    [Fact]
    public void SeveralRoles_AreAllReported()
    {
        var user = UserFrom(
            new Claim(JwtClaimTypes.Role, RoleConstants.SuperAdmin),
            new Claim(JwtClaimTypes.Role, RoleConstants.Admin));

        user.Roles.ShouldBe([RoleConstants.SuperAdmin, RoleConstants.Admin], ignoreOrder: true);
    }

    // A subject that is not a Guid comes back as null rather than throwing. The caller is then
    // treated as unidentified, which is the safe reading of a token this service cannot make sense
    // of.
    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("")]
    public void ASubjectThatIsNotAnIdentifier_ReadsAsNoUser(string subject)
    {
        UserFrom(new Claim(JwtClaimTypes.Subject, subject)).UserId.ShouldBeNull();
    }

    [Fact]
    public void AnAnonymousRequest_HasNoIdentity()
    {
        var user = UserFrom();

        user.UserId.ShouldBeNull();
        user.Email.ShouldBeNull();
        user.Roles.ShouldBeEmpty();
        user.IsAuthenticated.ShouldBeFalse();
    }

    // Background work runs with no request at all. Reading the identity there must answer "nobody"
    // rather than throwing, because a null HttpContext is the normal state outside a request.
    [Fact]
    public void NoRequestAtAll_AnswersNobody()
    {
        var user = new CurrentUserService(new HttpContextAccessor());

        user.UserId.ShouldBeNull();
        user.Email.ShouldBeNull();
        user.Roles.ShouldBeEmpty();
        user.IsAuthenticated.ShouldBeFalse();
    }

    private static CurrentUserService UserFrom(params Claim[] claims)
    {
        // The authentication type is what makes IsAuthenticated true: an identity built without one
        // counts as anonymous however many claims it holds.
        var identity = claims.Length == 0
            ? new ClaimsIdentity()
            : new ClaimsIdentity(claims, "TestScheme");

        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };

        return new CurrentUserService(new HttpContextAccessor { HttpContext = context });
    }
}
