using GamersCommunity.Core.Events;
using GamersCommunity.Core.Rabbit;
using Gateway.Core;
using Microsoft.Extensions.Options;
using ILogger = Serilog.ILogger;

namespace Gateway.Realtime;

/// <summary>
/// Learns the routes of the games that are running.
/// </summary>
public sealed class GameAnnouncementsSubscriber(
    IOptions<RabbitMQSettings> opts,
    GameRouteRegistry games,
    IIntegrationEventPublisher publisher,
    ILogger logger) : IntegrationEventSubscriber(opts, logger)
{
    protected override string Exchange => IntegrationExchanges.GameAnnouncements;

    protected override string Queue => IntegrationQueues.ForMicroservice(IntegrationExchanges.GameAnnouncements, "gateway");

    protected override bool Transient => true;

    // The Gateway keeps routes in memory only: ask the running games to announce themselves now.
    protected override Task OnSubscribedAsync(CancellationToken ct) => publisher.RequestGameDiscoveryAsync(ct);

    protected override Task HandleAsync(string type, string json, CancellationToken ct)
    {
        if (type == IntegrationEventTypes.GameAnnounced && IntegrationEventSerializer.Deserialize<GameAnnouncedEvent>(json) is { } received)
            games.Announce(received.Game);

        return Task.CompletedTask;
    }
}
