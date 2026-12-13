using System.Net;
using System.Security.Cryptography;
using Gateway.Tests.Support;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Tests.Http;

public sealed class GatewayAuthenticationTests : IDisposable
{
    private const string PrivateUrl = "/api/platform/Friends";

    private readonly GatewayFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Private_route_refuses_an_anonymous_caller_without_redirect()
    {
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync(PrivateUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Empty(_factory.Rpc.Calls);
    }

    [Fact]
    public async Task Public_route_accepts_an_anonymous_caller()
    {
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync("/api/platform/Countries");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(_factory.Rpc.SingleCall.Message.Caller);
    }

    [Theory]
    [InlineData("/api/platform/Users/42")]
    [InlineData("/api/platform/Users/7d1f1b1e-6c0f-4c55-9d11-0a6f0f1f2a3b")]
    public async Task Public_action_opens_a_private_resource(string url)
    {
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/platform/Friends")]
    [InlineData("GET", "/api/platform/Friends/1")]
    [InlineData("PUT", "/api/platform/Friends/1")]
    [InlineData("DELETE", "/api/platform/Friends/1")]
    [InlineData("POST", "/api/platform/Users/actions/Touch")]
    [InlineData("POST", "/api/platform/Users/1/actions/Touch")]
    public async Task Every_private_verb_refuses_an_anonymous_caller(string method, string url)
    {
        using var client = _factory.CreateClient(token: null);
        using var request = new HttpRequestMessage(new HttpMethod(method), url);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(_factory.Rpc.Calls);
    }

    [Fact]
    public async Task Username_falls_back_to_the_display_name()
    {
        var token = _factory.IdentityProvider.CreateToken(claims: new Dictionary<string, object> { ["name"] = "Display Name" });

        Assert.Equal(HttpStatusCode.OK, await CallAsync(token));

        Assert.Equal("Display Name", _factory.Rpc.SingleCall.Message.Caller?.Username);
    }

    [Theory]
    [InlineData("account")]
    [InlineData("gc-front")]
    [InlineData("gc-gateway-api")]
    public async Task Accepts_every_configured_audience(string audience)
    {
        Assert.Equal(HttpStatusCode.OK, await CallAsync(_factory.IdentityProvider.CreateToken(audience: audience)));
    }

    [Fact]
    public async Task Refuses_another_audience() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(_factory.IdentityProvider.CreateToken(audience: "other")));

    [Fact]
    public async Task Refuses_another_issuer() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(_factory.IdentityProvider.CreateToken(issuer: "https://evil.example/")));

    [Fact]
    public async Task Refuses_an_expired_token() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(_factory.IdentityProvider.CreateToken(expires: DateTime.UtcNow.AddMinutes(-10))));

    [Fact]
    public async Task Refuses_a_token_signed_by_another_key()
    {
        using var rsa = RSA.Create(2048);
        var forged = new RsaSecurityKey(rsa) { KeyId = "test-key" };

        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync(_factory.IdentityProvider.CreateToken(signingKey: forged)));
    }

    [Fact]
    public async Task Refuses_garbage() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await CallAsync("not-a-token"));

    [Fact]
    public async Task Access_token_in_the_query_string_is_ignored_outside_the_hubs()
    {
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync($"{PrivateUrl}?access_token={_factory.IdentityProvider.CreateToken()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Forwards_the_caller_identity_and_roles_from_the_token()
    {
        var token = _factory.IdentityProvider.CreateToken(
            subject: "abc-subject",
            claims: new Dictionary<string, object>
            {
                ["email"] = "player@example.test",
                ["preferred_username"] = "Éowyn",
                ["groups"] = new[] { "gc-admins", "gc-moderators" },
                ["realm_access"] = new Dictionary<string, object> { ["roles"] = new[] { "staff" } },
                ["resource_access"] = new Dictionary<string, object>
                {
                    ["gc-front"] = new Dictionary<string, object> { ["roles"] = new[] { "editor" } },
                },
            });

        Assert.Equal(HttpStatusCode.OK, await CallAsync(token));

        var caller = _factory.Rpc.SingleCall.Message.Caller;
        Assert.NotNull(caller);
        Assert.Equal("abc-subject", caller.Subject);
        Assert.Equal("player@example.test", caller.Email);
        Assert.Equal("Éowyn", caller.Username);
        Assert.Equal(["gc-admins", "gc-front:editor", "gc-moderators", "realm:staff"], caller.Roles.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Public_route_still_identifies_a_signed_in_caller()
    {
        using var client = _factory.CreateClient(_factory.IdentityProvider.CreateToken(subject: "abc-subject"));

        using var response = await client.GetAsync("/api/platform/Countries");

        Assert.Equal("abc-subject", _factory.Rpc.SingleCall.Message.Caller?.Subject);
    }

    [Theory]
    [InlineData(GatewayFactory.AllowedOrigin, true)]
    [InlineData("https://evil.example", false)]
    public async Task Cors_only_allows_the_configured_fronts(string origin, bool allowed)
    {
        using var client = _factory.CreateClient(token: null);
        using var request = new HttpRequestMessage(HttpMethod.Options, PrivateUrl);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        using var response = await client.SendAsync(request);

        Assert.Equal(allowed, response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins));
        if (allowed)
        {
            Assert.Equal(origin, Assert.Single(origins!));
            Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
        }
    }

    private async Task<HttpStatusCode> CallAsync(string token)
    {
        using var client = _factory.CreateClient(token);
        using var response = await client.GetAsync(PrivateUrl);
        return response.StatusCode;
    }
}
