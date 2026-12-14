using GamersCommunity.Core.Events;
using GamersCommunity.Core.Rabbit;
using Gateway.Core;
using Microsoft.Extensions.Options;
using ILogger = Serilog.ILogger;

namespace Gateway.Realtime;

/// <summary>
/// Learns from the Platform which games are open.
/// </summary>
public sealed class GameCatalogSubscriber(
    IOptions<RabbitMQSettings> opts,
    GameRouteRegistry games,
    IIntegrationEventPublisher publisher,
    ILogger logger) : IntegrationEventSubscriber(opts, logger)
{
    protected override string Exchange => IntegrationExchanges.GameCatalog;

    protected override string Queue => IntegrationQueues.ForMicroservice(IntegrationExchanges.GameCatalog, "gateway");

    protected override bool Transient => true;

    // Asks the Platform for its catalog now, once this queue can receive it.
    protected override Task OnSubscribedAsync(CancellationToken ct) => publisher.RequestGameDiscoveryAsync(ct);

    protected override Task HandleAsync(string type, string json, CancellationToken ct)
    {
        if (type == IntegrationEventTypes.GameCatalog && IntegrationEventSerializer.Deserialize<GameCatalogEvent>(json) is { } received)
            games.SetEnabled(received.EnabledGameIds);

        return Task.CompletedTask;
    }
}
