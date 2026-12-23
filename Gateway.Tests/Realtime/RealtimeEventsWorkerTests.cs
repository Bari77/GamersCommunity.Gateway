using System.Text.Json;
using GamersCommunity.Core.Realtime;
using Gateway.Tests.Support;
using Microsoft.Extensions.Options;
using Serilog;

namespace Gateway.Tests.Realtime;

/// <summary>
/// Broker to browser: an event published by a microservice crosses RabbitMQ, the worker and SignalR.
/// </summary>
[Collection(BrokerGatewayFactory.Collection)]
public sealed class RealtimeEventsWorkerTests : IAsyncLifetime
{
    private static readonly Guid PublicId = Guid.Parse("7d1f1b1e-6c0f-4c55-9d11-0a6f0f1f2a3b");
    private static readonly DateTime CreationDate = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private readonly string _alice = Guid.NewGuid().ToString();
    private readonly string _bob = Guid.NewGuid().ToString();
    private BrokerGatewayFactory? _factory;
    private RealtimeEventPublisher? _publisher;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_publisher is not null)
        {
            await _publisher.DisposeAsync();
        }

        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [RabbitFact]
    public async Task Message_created_reaches_each_recipient_once()
    {
        await using var alice = await ConnectAsync(_alice, "message.created");
        await using var bob = await ConnectAsync(_bob, "message.created");

        await PublishAsync(new
        {
            Type = "message.created",
            RecipientKeycloaks = new[] { _alice, _alice, "", _bob },
            Message = new { PublicId, ConversationPublicId = PublicId, Content = "Salut Éowyn", IdSender = 7, SenderNickname = "Bob", CreationDate, Kind = "" },
        });

        foreach (var client in new[] { alice, bob })
        {
            var payload = await client.ReceiveAsync();
            Assert.Equal(PublicId, payload.GetProperty("publicId").GetGuid());
            Assert.Equal("Salut Éowyn", payload.GetProperty("content").GetString());
            Assert.Equal(7, payload.GetProperty("idSender").GetInt32());
            Assert.Equal("text", payload.GetProperty("kind").GetString());
            Assert.Equal("2026-01-02T03:04:05.0000000Z", payload.GetProperty("creationDate").GetString());
        }
    }

    [RabbitFact]
    public async Task Conversation_updated_reaches_the_recipient()
    {
        await using var alice = await ConnectAsync(_alice, "conversation.updated");

        await PublishAsync(new { Type = "conversation.updated", RecipientKeycloaks = new[] { _alice }, ConversationPublicId = PublicId, Deleted = true });

        var payload = await alice.ReceiveAsync();
        Assert.Equal(PublicId, payload.GetProperty("publicId").GetGuid());
        Assert.True(payload.GetProperty("deleted").GetBoolean());
    }

    [RabbitFact]
    public async Task Friend_updated_reaches_both_players()
    {
        await using var alice = await ConnectAsync(_alice, "friend.updated");
        await using var bob = await ConnectAsync(_bob, "friend.updated");

        await PublishAsync(new { Type = "friend.updated", AskingKeycloak = _alice, ReceivingKeycloak = _bob, IdFriendAsking = 1, IdFriendReceive = 2, IdFriendStatus = 3, PublicId });

        foreach (var payload in new[] { await alice.ReceiveAsync(), await bob.ReceiveAsync() })
        {
            Assert.Equal(1, payload.GetProperty("idFriendAsking").GetInt32());
            Assert.Equal(2, payload.GetProperty("idFriendReceive").GetInt32());
            Assert.Equal(3, payload.GetProperty("idFriendStatus").GetInt32());
        }
    }

    [RabbitFact]
    public async Task Notification_created_reaches_the_recipient()
    {
        await using var alice = await ConnectAsync(_alice, "notification.created");

        await PublishAsync(new
        {
            Type = "notification.created",
            RecipientKeycloak = _alice,
            Notification = new { Id = 5, PublicId, IdUser = 9, Kind = "friend", Title = "Hi", LinkUrl = "/social", CreationDate },
        });

        var payload = await alice.ReceiveAsync();
        Assert.Equal(5, payload.GetProperty("id").GetInt32());
        Assert.Equal("Hi", payload.GetProperty("title").GetString());
        Assert.Equal("/social", payload.GetProperty("linkUrl").GetString());
        Assert.False(payload.GetProperty("isRead").GetBoolean());
    }

    [RabbitFact]
    public async Task Report_queue_updated_reaches_the_staff()
    {
        await using var alice = await ConnectAsync(_alice, "report.queue.updated");

        await PublishAsync(new { Type = "report.queue.updated", RecipientKeycloaks = new[] { _alice }, OpenCount = 4 });

        Assert.Equal(4, (await alice.ReceiveAsync()).GetProperty("openCount").GetInt32());
    }

    [RabbitFact]
    public async Task Lfg_messages_reach_the_followers_of_their_game_untouched()
    {
        StartGateway();
        await using var chess = new HubClient(_factory!, "hubs/lfg?game=chessarena", "lfg.message.created");
        await using var other = new HubClient(_factory!, "hubs/lfg?game=othergame", "lfg.message.created");
        await chess.StartAsync();
        await other.StartAsync();

        await PublishAsync(Lfg("", "no game"));
        await PublishAsync(Lfg("othergame", "other body"));
        await PublishAsync(Lfg("chessarena", "chess body"));

        var received = await chess.ReceiveAsync();
        Assert.Equal("chess body", received.GetProperty("body").GetString());
        Assert.Equal(1800, received.GetProperty("gameSpecificRating").GetInt32());
        Assert.Equal("2026-01-02T03:04:05.0000000Z", received.GetProperty("creationDate").GetString());
        Assert.Equal("other body", (await other.ReceiveAsync()).GetProperty("body").GetString());
    }

    [RabbitFact]
    public async Task Deleted_lfg_messages_reach_the_followers_of_their_game()
    {
        StartGateway();
        await using var chess = new HubClient(_factory!, "hubs/lfg?game=chessarena", "lfg.message.deleted");
        await chess.StartAsync();

        await PublishAsync(new { Type = "lfg.message.deleted", Game = "othergame", Message = new { PublicId = Guid.NewGuid() } });
        await PublishAsync(new { Type = "lfg.message.deleted", Game = "chessarena", Message = new { PublicId, Kind = "lfg" } });

        var received = await chess.ReceiveAsync();
        Assert.Equal(PublicId, received.GetProperty("publicId").GetGuid());
        Assert.Equal("lfg", received.GetProperty("kind").GetString());
    }

    [RabbitFact]
    public async Task Invalid_events_do_not_stop_the_worker()
    {
        await using var alice = await ConnectAsync(_alice, "report.queue.updated");

        await PublishAsync(new { Type = "message.created" });
        await PublishAsync(new { Type = "unknown.event" });
        await PublishAsync(new { Type = 12 });
        await PublishAsync(JsonSerializer.SerializeToElement("not an object"));
        await PublishAsync(new { Type = "report.queue.updated", RecipientKeycloaks = new[] { _alice }, OpenCount = 1 });

        Assert.Equal(1, (await alice.ReceiveAsync()).GetProperty("openCount").GetInt32());
    }

    private static object Lfg(string game, string body) => new
    {
        Type = "lfg.message.created",
        Game = game,
        Message = new { PublicId, Kind = "lfg", Body = body, GameSpecificRating = 1800, CreationDate },
    };

    private void StartGateway()
    {
        _factory ??= new BrokerGatewayFactory();
        _ = _factory.Server;
        _publisher ??= new RealtimeEventPublisher(Options.Create(BrokerGatewayFactory.Broker), Log.Logger);
    }

    private async Task<HubClient> ConnectAsync(string subject, string method)
    {
        StartGateway();
        var client = new HubClient(
            _factory!, $"hubs/messenger?access_token={TestTokens.Create(subject: subject)}", method);
        await client.StartAsync();
        return client;
    }

    private Task PublishAsync<T>(T payload) => _publisher!.PublishAsync(payload);
}
