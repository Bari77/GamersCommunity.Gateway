using GamersCommunity.Core.Events;
using GamersCommunity.Core.Rabbit;
using Gateway.Core;
using Microsoft.Extensions.Options;
using ILogger = Serilog.ILogger;

namespace Gateway.Realtime;

/// <summary>
/// Learns from the Platform which games are open.
/// </summary>
public sealed class GameCatalogSubscriber(IOptions<RabbitMQSettings> opts, GameRouteRegistry games, ILogger logger)
    : IntegrationEventSubscriber(opts, logger)
{
    protected override string Exchange => IntegrationExchanges.GameCatalog;

    protected override string Queue => IntegrationQueues.ForMicroservice(IntegrationExchanges.GameCatalog, "gateway");

    protected override bool Transient => true;

    protected override Task HandleAsync(string type, string json, CancellationToken ct)
    {
        if (type == IntegrationEventTypes.GameCatalog && IntegrationEventSerializer.Deserialize<GameCatalogEvent>(json) is { } received)
            games.SetEnabled(received.EnabledGameIds);

        return Task.CompletedTask;
    }
}
