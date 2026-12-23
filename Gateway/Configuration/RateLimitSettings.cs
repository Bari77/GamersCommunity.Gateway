namespace Gateway.Configuration;

/// <summary>
/// General rate limit of the API (<c>AppSettings:RateLimit</c>), counted per account, or per address for visitors.
/// </summary>
public sealed class RateLimitSettings
{
    /// <summary>
    /// Requests accepted at once: a page sends many calls when it opens.
    /// </summary>
    public int Burst { get; set; } = 300;

    /// <summary>
    /// Requests given back every second, up to <see cref="Burst"/>.
    /// </summary>
    public int RequestsPerSecond { get; set; } = 10;

    public bool IsValid() => Burst > 0 && RequestsPerSecond > 0;
}
