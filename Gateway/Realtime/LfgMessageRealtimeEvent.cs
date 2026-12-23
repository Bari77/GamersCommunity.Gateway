using System.Text.Json;

namespace Gateway.Realtime;

/// <summary>
/// Looking-for-group message of a game, just posted or just deleted.
/// </summary>
public sealed class LfgMessageRealtimeEvent
{
    /// <summary>
    /// Microservice id of the game.
    /// </summary>
    public string? Game { get; init; }

    /// <summary>
    /// Message as the game wrote it. Forwarded untouched: its shape belongs to the game.
    /// </summary>
    public JsonElement Message { get; init; }
}
