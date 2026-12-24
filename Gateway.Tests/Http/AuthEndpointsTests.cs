using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GamersCommunity.Core.Exceptions;
using Gateway.Endpoints;
using Gateway.Tests.Support;

namespace Gateway.Tests.Http;

public sealed class AuthEndpointsTests : IDisposable
{
    private const string AccountId = "11111111-2222-3333-4444-555555555555";
    private const string RefreshToken = "REFRESH";

    private readonly GatewayFactory _factory = new();
    private readonly HttpClient _client;

    public AuthEndpointsTests()
    {
        _client = _factory.CreateClient(token: null);
        _factory.Rpc.Reply = call => call.Message.Resource == "Accounts"
            ? $$"""{"accountId":"{{AccountId}}","email":"player@example.test","refreshToken":"{{RefreshToken}}","expirationDate":"2099-01-01T00:00:00Z"}"""
            : "null";
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Registers_with_the_birth_date_and_the_terms()
    {
        using var response = await _client.PostAsJsonAsync(
            "/api/auth/register", new { email = "player@example.test", password = "secret", birthDate = "2000-01-31", termsVersion = 1 });

        var call = _factory.Rpc.SingleCall.Message;
        Assert.Equal("Register", call.Action);
        Assert.Equal("""{"email":"player@example.test","password":"secret","birthDate":"2000-01-31","termsVersion":1}""", call.Data);
        await AssertSessionAsync(response);
    }

    [Theory]
    [InlineData("login", "Login")]
    public async Task Opens_a_session_with_a_password(string route, string action)
    {
        using var response = await _client.PostAsJsonAsync($"/api/auth/{route}", new { email = "player@example.test", password = "secret" });

        var call = _factory.Rpc.SingleCall;
        Assert.Equal("platform_queue", call.Queue);
        Assert.Equal("Accounts", call.Message.Resource);
        Assert.Equal(action, call.Message.Action);
        Assert.Equal("""{"email":"player@example.test","password":"secret"}""", call.Message.Data);
        await AssertSessionAsync(response);
    }

    [Fact]
    public async Task Opens_a_session_with_google()
    {
        using var response = await _client.PostAsJsonAsync("/api/auth/google", new { credential = FakeGoogleTokenVerifier.ValidCredential });

        Assert.Equal(
            """{"subject":"g-1","email":"player@gmail.test","emailVerified":true,"password":null,"birthDate":null,"termsVersion":null}""", _factory.Rpc.SingleCall.Message.Data);
        await AssertSessionAsync(response);
    }

    [Theory]
    [InlineData("forged")]
    [InlineData(null)]
    public async Task Refuses_a_google_token_that_is_not_valid(string? credential)
    {
        using var response = await _client.PostAsJsonAsync("/api/auth/google", new { credential });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Rpc.Calls);
    }

    [Fact]
    public async Task Refresh_uses_the_cookie()
    {
        using var response = await SendWithCookieAsync("refresh");

        Assert.Equal("Refresh", _factory.Rpc.SingleCall.Message.Action);
        Assert.Equal($$"""{"refreshToken":"{{RefreshToken}}"}""", _factory.Rpc.SingleCall.Message.Data);
        await AssertSessionAsync(response);
    }

    [Theory]
    [InlineData("refresh")]
    [InlineData("logout")]
    public async Task Visitor_without_a_session_gets_no_error(string route)
    {
        using var response = await _client.PostAsync($"/api/auth/{route}", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(_factory.Rpc.Calls);
    }

    [Fact]
    public async Task Expired_session_removes_the_cookie()
    {
        _factory.Rpc.Reply = _ => throw new RpcException("SESSION_EXPIRED", "expired");

        using var response = await SendWithCookieAsync("refresh");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.StartsWith($"{AuthEndpoints.RefreshCookie}=; expires=Thu, 01 Jan 1970", SetCookie(response));
    }

    [Fact]
    public async Task Refresh_keeps_the_cookie_when_platform_does_not_answer()
    {
        _factory.Rpc.Reply = _ => throw new RpcException("TIMEOUT", "timeout");

        using var response = await SendWithCookieAsync("refresh");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Logout_ends_the_session_and_removes_the_cookie()
    {
        using var response = await SendWithCookieAsync("logout");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Logout", _factory.Rpc.SingleCall.Message.Action);
        Assert.StartsWith($"{AuthEndpoints.RefreshCookie}=;", SetCookie(response));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deletes_the_account_of_the_token_only(bool withGoogle)
    {
        using var client = _factory.CreateClient(TestTokens.Create());
        var other = Guid.NewGuid();
        object body = withGoogle
            ? new { credential = FakeGoogleTokenVerifier.ValidCredential, accountId = other }
            : new { password = "secret", accountId = other };

        using var response = await client.PostAsJsonAsync("/api/auth/delete", body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.StartsWith($"{AuthEndpoints.RefreshCookie}=;", SetCookie(response));
        var call = _factory.Rpc.SingleCall.Message;
        Assert.Equal("Delete", call.Action);
        var data = JsonSerializer.Deserialize<JsonElement>(call.Data!);
        Assert.Equal(AccountId, data.GetProperty("accountId").GetString());
        Assert.Equal(withGoogle ? null : "secret", data.GetProperty("password").GetString());
        Assert.Equal(withGoogle ? "g-1" : null, data.GetProperty("googleSubject").GetString());
    }

    [Fact]
    public async Task Deletion_needs_a_signed_in_player_and_a_valid_google_token()
    {
        using var visitor = await _client.PostAsJsonAsync("/api/auth/delete", new { password = "secret" });
        Assert.Equal(HttpStatusCode.Unauthorized, visitor.StatusCode);

        using var client = _factory.CreateClient(TestTokens.Create());
        using var forged = await client.PostAsJsonAsync("/api/auth/delete", new { credential = "forged" });
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Empty(_factory.Rpc.Calls);
    }

    [Theory]
    [InlineData("INVALID_CREDENTIALS", HttpStatusCode.Forbidden)]
    [InlineData("LAST_ADMIN", HttpStatusCode.Conflict)]
    public async Task Refused_deletion_keeps_the_session(string code, HttpStatusCode status)
    {
        _factory.Rpc.Reply = _ => throw new RpcException(code, "refused");
        using var client = _factory.CreateClient(TestTokens.Create());

        using var response = await client.PostAsJsonAsync("/api/auth/delete", new { password = "wrong" });

        Assert.Equal(status, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("INVALID_EMAIL", HttpStatusCode.BadRequest)]
    [InlineData("INVALID_CREDENTIALS", HttpStatusCode.Unauthorized)]
    [InlineData("EMAIL_TAKEN", HttpStatusCode.Conflict)]
    [InlineData("ACCOUNT_LOCKED", HttpStatusCode.TooManyRequests)]
    [InlineData("SQL_DOWN", HttpStatusCode.InternalServerError)]
    public async Task Refusals_keep_their_code(string code, HttpStatusCode status)
    {
        _factory.Rpc.Reply = _ => throw new RpcException(code, "refused");

        using var response = await _client.PostAsJsonAsync("/api/auth/login", new { email = "a@b.test", password = "x" });

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("Code").GetString());
    }

    [Fact]
    public async Task Password_attempts_are_limited()
    {
        // More than two windows can accept, in case the minute ends during the loop.
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 45; i++)
        {
            using var response = await _client.PostAsJsonAsync("/api/auth/login", new { email = "a@b.test", password = "x" });
            statuses.Add(response.StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    [Fact]
    public async Task Accounts_service_is_not_reachable_through_the_generic_routes()
    {
        using var client = _factory.CreateClient(TestTokens.Create());

        using var response = await client.PostAsJsonAsync("/api/platform/Accounts/actions/Google", new { subject = "g-1" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(_factory.Rpc.Calls);
    }

    private static string SetCookie(HttpResponseMessage response) => Assert.Single(response.Headers.GetValues("Set-Cookie"));

    private async Task<HttpResponseMessage> SendWithCookieAsync(string route)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/auth/{route}");
        request.Headers.Add("Cookie", $"{AuthEndpoints.RefreshCookie}={RefreshToken}");
        return await _client.SendAsync(request);
    }

    /// <summary>
    /// The refresh token only travels in the cookie, and the access token opens the private routes.
    /// </summary>
    private async Task AssertSessionAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = SetCookie(response);
        Assert.StartsWith($"{AuthEndpoints.RefreshCookie}={RefreshToken};", cookie);
        foreach (var flag in new[] { "path=/api/auth", "secure", "samesite=strict", "httponly" })
            Assert.Contains(flag, cookie);

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(RefreshToken, body);
        var token = JsonSerializer.Deserialize<JsonElement>(body);
        Assert.Equal(AccountId, token.GetProperty("accountId").GetString());
        Assert.Equal(900, token.GetProperty("expiresIn").GetInt32());

        _factory.Rpc.Calls.Clear();
        using var client = _factory.CreateClient(token.GetProperty("accessToken").GetString());
        using var friends = await client.GetAsync("/api/platform/Friends");
        Assert.Equal(HttpStatusCode.OK, friends.StatusCode);
        Assert.Equal(AccountId, _factory.Rpc.SingleCall.Message.Caller?.Subject);
        Assert.Equal("player@example.test", _factory.Rpc.SingleCall.Message.Caller?.Email);
    }
}
