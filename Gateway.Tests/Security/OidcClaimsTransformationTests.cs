using System.Security.Claims;
using Gateway.Security;

namespace Gateway.Tests.Security;

public class OidcClaimsTransformationTests
{
    private readonly OidcClaimsTransformation _transformation = new();

    [Fact]
    public async Task Flattens_realm_client_and_group_roles()
    {
        var roles = await RolesAsync(
            new Claim("realm_access", """{"roles":["staff",12]}"""),
            new Claim("resource_access", """{"gc-front":{"roles":["editor"]},"other":{}}"""),
            new Claim("groups", "gc-admins"),
            new Claim("groups", """["gc-moderators",""," ",3]"""));

        Assert.Equal(["realm:staff", "gc-front:editor", "gc-admins", "gc-moderators"], roles);
    }

    [Fact]
    public async Task Does_not_duplicate_roles()
    {
        var roles = await RolesAsync(
            new Claim(ClaimTypes.Role, "gc-admins"),
            new Claim("groups", "gc-admins"),
            new Claim("groups", """["gc-admins"]"""),
            new Claim("realm_access", """{"roles":["a","a"]}"""),
            new Claim("resource_access", """{"c":{"roles":["b","b"]}}"""));

        Assert.Equal(["gc-admins", "realm:a", "c:b"], roles);
    }

    [Theory]
    [InlineData("realm_access", "not json")]
    [InlineData("realm_access", """{"roles":"staff"}""")]
    [InlineData("realm_access", "{}")]
    [InlineData("resource_access", "not json")]
    [InlineData("resource_access", """{"gc-front":{"roles":"editor"}}""")]
    [InlineData("groups", "[broken")]
    [InlineData("groups", " ")]
    public async Task Ignores_malformed_claims(string type, string value) =>
        Assert.Empty(await RolesAsync(new Claim(type, value)));

    [Fact]
    public async Task Leaves_the_original_identity_untouched_and_runs_once()
    {
        var original = Principal(new Claim("groups", "gc-admins"));

        var first = await _transformation.TransformAsync(original);
        var second = await _transformation.TransformAsync(first);

        Assert.Empty(original.FindAll(ClaimTypes.Role));
        Assert.NotSame(original, first);
        Assert.Same(first, second);
    }

    [Fact]
    public async Task Ignores_anonymous_callers()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim("groups", "gc-admins")]));

        Assert.Same(anonymous, await _transformation.TransformAsync(anonymous));
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    private async Task<IEnumerable<string>> RolesAsync(params Claim[] claims) =>
        (await _transformation.TransformAsync(Principal(claims))).FindAll(ClaimTypes.Role).Select(c => c.Value);
}
