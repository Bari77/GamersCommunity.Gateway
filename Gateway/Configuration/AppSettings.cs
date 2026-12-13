namespace Gateway.Configuration;

/// <summary>
/// App settings representation class
/// </summary>
public sealed class AppSettings
{
    public AuthSettings Auth { get; set; } = new();

    /// <summary>
    /// Allowed origins
    /// </summary>
    public string[] AllowedOrigins { get; set; } = [];
}
