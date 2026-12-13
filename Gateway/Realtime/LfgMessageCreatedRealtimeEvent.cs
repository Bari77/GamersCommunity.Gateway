using System.Text.Json;

namespace Gateway.Realtime;

/// <summary>
/// New looking-for-group message of a game.
/// </summary>
public sealed class LfgMessageCreatedRealtimeEvent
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
