using System.Net;
using System.Text.Json;
using GamersCommunity.Core.Enums;
using GamersCommunity.Core.Events;
using GamersCommunity.Core.Games;
using Gateway.Core;
using Gateway.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Serilog.Core;

namespace Gateway.Tests.Routing;

[Collection(BrokerGatewayFactory.Collection)]
public sealed class GameRouteRegistryTests
{
    private static readonly GameManifest Chess = new()
    {
        Slug = "chess-arena",
        Title = "Chess Arena",
        Genre = "Board",
        Front = new GameFrontManifest { Url = "https://chess.example", Remote = "chess", Export = "routes", Logo = "logo.png" },
        Resources =
        [
            new GameResourceManifest { Name = "Health", Type = BusServiceTypeEnum.INFRA, Public = ["Check"] },
            new GameResourceManifest { Name = "Clubs", Public = ["List"], Private = ["Create"] },
        ],
    };

    [Fact]
    public async Task A_game_is_routed_once_announced_and_enabled()
    {
        using var factory = new GatewayFactory();
        using var client = factory.CreateClient(token: null);
        var games = factory.Services.GetRequiredService<GameRouteRegistry>();
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(client));

        games.Announce(Chess);
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(client));

        games.SetEnabled(["chessarena"]);
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client));
        Assert.Equal("chessarena_queue", factory.Rpc.SingleCall.Queue);

        games.SetEnabled([]);
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(client));
    }

    [Fact]
    public async Task Only_the_announced_actions_are_open_and_private_ones_need_a_token()
    {
        using var factory = new GatewayFactory();
        Open(factory);
        using var visitor = factory.CreateClient(token: null);
        using var player = factory.CreateClient(factory.IdentityProvider.CreateToken());

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsync("/api/chessarena/Clubs", new StringContent("{}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.DeleteAsync("/api/chessarena/Clubs/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await player.PostAsync("/api/chessarena/Clubs/actions/Wipe", new StringContent("{}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await player.DeleteAsync("/api/chessarena/Clubs/1")).StatusCode);
        Assert.Empty(factory.Rpc.Calls);

        Assert.Equal(HttpStatusCode.Created, (await player.PostAsync("/api/chessarena/Clubs", new StringContent("{}"))).StatusCode);
    }

    [Fact]
    public async Task Availability_tells_whether_the_game_answers()
    {
        using var factory = new GatewayFactory();
        Open(factory);
        using var client = factory.CreateClient(token: null);

        Assert.False(await IsAvailableAsync());
        factory.Rpc.ActiveQueues.Add("chessarena_queue");
        Assert.True(await IsAvailableAsync());

        async Task<bool> IsAvailableAsync()
        {
            using var json = JsonDocument.Parse(await client.GetStringAsync("/api/gateway/availability"));
            return json.RootElement.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("id").GetString() == "chessarena").GetProperty("available").GetBoolean();
        }
    }

    [Fact]
    public void A_game_cannot_take_over_a_configured_microservice_or_open_its_writes()
    {
        var options = Options.Create(new Configuration.GatewayRoutingSettings
        {
            Microservices = [new Configuration.MicroserviceRoute { Id = "chessarena", Queue = "original" }],
        });
        var games = new GameRouteRegistry(options, Logger.None);

        games.Announce(Chess);
        games.Announce(Chess with
        {
            Slug = "open-bar",
            Resources = [new GameResourceManifest { Name = "Clubs", Public = ["Delete"] }],
        });
        games.SetEnabled(["chessarena", "openbar"]);

        Assert.Empty(games.Routes);
        Assert.Equal("original", new GatewayRouter(options, games).ResolveQueue("chessarena"));
    }

    [Fact]
    public void A_redeployed_game_replaces_its_routes()
    {
        var games = new GameRouteRegistry(Options.Create(new Configuration.GatewayRoutingSettings()), Logger.None);
        games.SetEnabled(["chessarena"]);

        games.Announce(Chess);
        games.Announce(Chess with { Resources = [new GameResourceManifest { Name = "Duels", Public = ["List"] }] });

        Assert.Equal("Duels", Assert.Single(Assert.Single(games.Routes).Resources).Name);
    }

    [RabbitFact]
    public async Task Announcements_open_the_game_through_the_broker()
    {
        using var factory = new BrokerGatewayFactory();
        using var client = factory.CreateClient(token: null);
        await using var publisher = new RabbitIntegrationEventPublisher(Options.Create(BrokerGatewayFactory.Broker), Logger.None);

        var status = HttpStatusCode.NotFound;
        for (var attempt = 0; status != HttpStatusCode.OK && attempt < 75; attempt++)
        {
            await publisher.PublishAsync(IntegrationExchanges.GameAnnouncements, new GameAnnouncedEvent { Game = Chess });
            await publisher.PublishAsync(IntegrationExchanges.GameCatalog, new GameCatalogEvent { EnabledGameIds = ["chessarena"] });
            await Task.Delay(200);
            status = await GetStatusAsync(client);
        }

        Assert.Equal(HttpStatusCode.OK, status);
    }

    private static void Open(GatewayFactory factory)
    {
        var games = factory.Services.GetRequiredService<GameRouteRegistry>();
        games.Announce(Chess);
        games.SetEnabled(["chessarena"]);
    }

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/chessarena/Clubs");
        return response.StatusCode;
    }
}
