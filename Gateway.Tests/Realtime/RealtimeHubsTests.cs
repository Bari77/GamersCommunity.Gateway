using System.Net;
using Gateway.Hubs;
using Gateway.Realtime;
using Gateway.Tests.Support;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests.Realtime;

public sealed class RealtimeHubsTests : IDisposable
{
    private const string Subject = "AAAAAAAA-2222-3333-4444-555555555555";

    private readonly GatewayFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Messenger_refuses_an_anonymous_connection()
    {
        await using var client = new HubClient(_factory, "hubs/messenger", "ping");

        var error = await Assert.ThrowsAsync<HttpRequestException>(client.StartAsync);

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    [Fact]
    public async Task Messenger_joins_the_user_group_with_the_token_of_the_query_string()
    {
        var token = _factory.IdentityProvider.CreateToken(subject: Subject);
        await using var client = new HubClient(_factory, $"hubs/messenger?access_token={token}", "ping");
        await client.StartAsync();

        await _factory.Services.GetRequiredService<IHubContext<MessengerHub>>()
            .Clients.Group(RealtimeGroups.User(Subject.ToLowerInvariant()))
            .SendAsync("ping", new { At = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified) });

        var payload = await client.ReceiveAsync();
        Assert.Equal("2026-01-02T03:04:05.0000000Z", payload.GetProperty("at").GetString());
    }

    [Fact]
    public async Task Lfg_hub_is_public_and_separates_the_games()
    {
        await using var chess = new HubClient(_factory, "hubs/lfg?game=chessarena", "ping");
        await using var other = new HubClient(_factory, "hubs/lfg?game=OtherGame", "ping");
        await chess.StartAsync();
        await other.StartAsync();

        var hub = _factory.Services.GetRequiredService<IHubContext<LfgHub>>();
        await hub.Clients.Group(RealtimeGroups.Lfg("ChessArena")).SendAsync("ping", "chess");
        await hub.Clients.Group(RealtimeGroups.Lfg("othergame")).SendAsync("ping", "other");

        Assert.Equal("chess", (await chess.ReceiveAsync()).GetString());
        Assert.Equal("other", (await other.ReceiveAsync()).GetString());
    }

    [Theory]
    [InlineData("AAAAAAAA222233334444555555555555", "user:aaaaaaaa-2222-3333-4444-555555555555")]
    [InlineData("not-a-guid", "user:not-a-guid")]
    public void User_group_normalizes_the_subject(string subject, string expected) =>
        Assert.Equal(expected, RealtimeGroups.User(subject));
}
