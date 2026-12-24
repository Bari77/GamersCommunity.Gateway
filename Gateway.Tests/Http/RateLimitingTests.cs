using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Security;
using Gateway.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Gateway.Tests.Http;

public sealed class RateLimitingTests : IDisposable
{
    private const string Url = "/api/platform/Countries";
    private const int Burst = 3;

    private readonly GatewayFactory _factory = new();
    private readonly WebApplicationFactory<APIGateway.Program> _limited;

    public RateLimitingTests()
    {
        _limited = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AppSettings:RateLimit:Burst", $"{Burst}");
            builder.UseSetting("AppSettings:RateLimit:RequestsPerSecond", "1");
        });
    }

    public void Dispose()
    {
        _limited.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Too_many_requests_are_refused_before_the_bus()
    {
        using var client = CreateClient();

        using var refused = await SendUntilRefusedAsync(client);

        var accepted = _factory.Rpc.Calls.Count;
        Assert.InRange(accepted, Burst, 40);
        Assert.True(refused.Headers.RetryAfter?.Delta >= TimeSpan.FromSeconds(1));
        Assert.Equal(GatewayFactory.AllowedOrigin, Assert.Single(refused.Headers.GetValues("Access-Control-Allow-Origin")));
        var body = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("TOO_MANY_REQUESTS", body.GetProperty("Code").GetString());
    }

    [Fact]
    public async Task Each_account_has_its_own_allowance()
    {
        using var visitor = CreateClient();
        using var first = CreateClient(TestTokens.Create(subject: "first"));
        using var second = CreateClient(TestTokens.Create(subject: "second"));

        using var visitorRefused = await SendUntilRefusedAsync(visitor);
        using var firstRefused = await SendUntilRefusedAsync(first);
        using var accepted = await second.GetAsync(Url);

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task A_forged_token_does_not_give_a_new_allowance()
    {
        using var visitor = CreateClient();
        using var forged = CreateClient(TestTokens.Create(signingKey: "another-signing-key-of-at-least-32-bytes"));

        // The allowance refills during the test, so both drain it: the forged calls must be refused soon after.
        using var visitorRefused = await SendUntilRefusedAsync(visitor);
        _factory.Rpc.Calls.Clear();
        using var forgedRefused = await SendUntilRefusedAsync(forged);

        Assert.True(_factory.Rpc.Calls.Count < Burst);
    }

    [Fact]
    public async Task Public_report_form_has_its_own_smaller_allowance()
    {
        using var client = _factory.CreateClient(token: null);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            using var response = await client.PostAsJsonAsync("/api/platform/Reports/actions/Submit", new { reason = "x" });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([.. Enumerable.Repeat(HttpStatusCode.OK, 5), HttpStatusCode.TooManyRequests], statuses);
        using var other = await client.GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Default_allowance_lets_a_heavy_page_load()
    {
        using var client = _factory.CreateClient(TestTokens.Create());

        var responses = await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => client.GetAsync(Url)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa::1", "2001:db8:1:2::")]
    [InlineData(null, "unknown")]
    public void Counts_visitors_by_network(string? address, string expected) =>
        Assert.Equal(expected, RateLimitingExtensions.GetNetwork(address is null ? null : IPAddress.Parse(address)));

    private static async Task<HttpResponseMessage> SendUntilRefusedAsync(HttpClient client)
    {
        for (var i = 0; i < 40; i++)
        {
            var response = await client.GetAsync(Url);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return response;

            response.Dispose();
        }

        throw new InvalidOperationException("The rate limit never applied.");
    }

    private HttpClient CreateClient(string? token = null)
    {
        var client = _limited.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", GatewayFactory.AllowedOrigin);
        if (token is not null)
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        return client;
    }
}
