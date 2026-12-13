using System.Threading.RateLimiting;
using Gateway.Abstractions;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace Gateway.Security;

public static class AuthenticationExtensions
{
    /// <summary>
    /// Rate limit of the routes that try a password or create an account.
    /// </summary>
    public const string RateLimitPolicy = "auth";

    private const int AttemptsPerMinute = 20;

    public static IServiceCollection AddGatewayAuthentication(this IServiceCollection services)
    {
        services.AddSingleton<AccessTokenService>();
        services.AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<AccessTokenService>((options, tokens) =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = tokens.ValidationParameters;
            options.Events = new JwtBearerEvents
            {
                // Browsers cannot set a header on a WebSocket.
                OnMessageReceived = ctx =>
                {
                    var accessToken = ctx.Request.Query["access_token"];
                    if (!string.IsNullOrEmpty(accessToken) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    {
                        ctx.Token = accessToken;
                    }

                    return Task.CompletedTask;
                },
            };
        });
        services.AddAuthorization();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = AttemptsPerMinute, Window = TimeSpan.FromMinutes(1) }));
        });

        return services;
    }
}
