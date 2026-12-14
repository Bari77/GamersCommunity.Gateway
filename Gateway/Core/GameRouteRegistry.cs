using System.Collections.Immutable;
using GamersCommunity.Core.Games;
using Gateway.Configuration;
using Gateway.Enums;
using Microsoft.Extensions.Options;
using ILogger = Serilog.ILogger;

namespace Gateway.Core;

/// <summary>
/// Routes of the games that are running, kept in memory.
/// </summary>
/// <remarks>
/// A game is reachable only when it announced its manifest <b>and</b> the Platform lists it as enabled. The Gateway
/// asks for both when it starts (and they are repeated every few minutes), so a restarted Gateway fills itself again. A game that goes silent keeps its routes:
/// its calls then fail as unavailable, they do not disappear.
/// </remarks>
public sealed class GameRouteRegistry(IOptions<GatewayRoutingSettings> options, ILogger logger)
{
    private readonly HashSet<string> _configuredIds =
        options.Value.Microservices.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private ImmutableDictionary<string, MicroserviceRoute> _announced =
        ImmutableDictionary.Create<string, MicroserviceRoute>(StringComparer.OrdinalIgnoreCase);

    private ImmutableHashSet<string> _enabled = ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Routes of every game that is both announced and enabled.
    /// </summary>
    public IEnumerable<MicroserviceRoute> Routes
    {
        get
        {
            var enabled = _enabled;
            return _announced.Values.Where(route => enabled.Contains(route.Id));
        }
    }

    public MicroserviceRoute? Find(string id) =>
        _enabled.Contains(id) ? _announced.GetValueOrDefault(id) : null;

    /// <summary>
    /// Stores the routes of a game, unless its manifest breaks a rule or takes the id of a configured microservice.
    /// </summary>
    public void Announce(GameManifest game)
    {
        var errors = GameManifestValidator.Validate(game);
        if (errors.Count > 0 || _configuredIds.Contains(game.Id))
        {
            logger.Warning("Refused the routes of game '{Slug}': {Errors}", game.Slug, string.Join(" ", errors));
            return;
        }

        var route = new MicroserviceRoute
        {
            Id = game.Id,
            Queue = game.Queue,
            Scope = AccessScope.Private,
            Resources = [.. game.Resources.Select(ToRoute)],
        };
        ImmutableInterlocked.AddOrUpdate(ref _announced, game.Id, route, (_, _) => route);
    }

    /// <summary>
    /// Replaces the list of enabled games.
    /// </summary>
    public void SetEnabled(IEnumerable<string> gameIds) =>
        Interlocked.Exchange(ref _enabled, gameIds.ToImmutableHashSet(StringComparer.OrdinalIgnoreCase));

    private static ResourceRoute ToRoute(GameResourceManifest resource) => new()
    {
        Name = resource.Name,
        Type = resource.Type,
        Scope = AccessScope.Private,
        Actions =
        [
            .. resource.Public.Select(name => new ActionRoute { Name = name, Scope = AccessScope.Public }),
            .. resource.Private.Select(name => new ActionRoute { Name = name, Scope = AccessScope.Private }),
        ],
    };
}
