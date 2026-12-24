using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Gateway.Abstractions;
using Gateway.Configuration;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Gateway.Security;

public static class RateLimitingExtensions
{
    /// <summary>
    /// Stricter limit of the routes that try a password or create an account, on top of the general one.
    /// </summary>
    public const string AuthPolicy = "auth";

    private const int AuthAttemptsPerMinute = 20;
    private const int Ipv6NetworkBytes = 8;

    public static IServiceCollection AddGatewayRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<AppSettings>>((options, settings) =>
        {
            var limit = settings.Value.RateLimit;

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetTokenBucketLimiter(GetCaller(context), _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = limit.Burst,
                        TokensPerPeriod = limit.RequestsPerSecond,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                    })),
                PartitionedRateLimiter.Create<HttpContext, string>(GetActionPartition));
            options.AddPolicy(AuthPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                GetNetwork(context.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = AuthAttemptsPerMinute, Window = TimeSpan.FromMinutes(1) }));
        });

        return services;
    }

    /// <summary>
    /// Address of a visitor. One IPv6 subscriber owns a whole /64, so changing address inside it gives no new allowance.
    /// </summary>
    public static string GetNetwork(IPAddress? address)
    {
        if (address is null)
            return "unknown";

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return address.ToString();

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, Ipv6NetworkBytes, bytes.Length - Ipv6NetworkBytes);
        return new IPAddress(bytes).ToString();
    }

    /// <summary>
    /// Own allowance of the actions that declare one (<see cref="ActionRoute.PerMinute"/>).
    /// </summary>
    private static RateLimitPartition<string> GetActionPartition(HttpContext context)
    {
        var route = context.Request.RouteValues;
        if (route["ms"] is not string ms || route["resource"] is not string resource || route["action"] is not string action)
            return RateLimitPartition.GetNoLimiter("none");

        var router = context.RequestServices.GetRequiredService<IGatewayRouter>();
        return router.GetLimitPerMinute(ms, resource, action) is { } perMinute
            ? RateLimitPartition.GetFixedWindowLimiter(
                $"{ms}/{resource}/{action}/{GetNetwork(context.Connection.RemoteIpAddress)}".ToUpperInvariant(),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter("none");
    }

    /// <summary>
    /// Players who share an address (home, school) each have their own allowance once signed in.
    /// </summary>
    private static string GetCaller(HttpContext context) =>
        context.User.FindFirst("sub")?.Value is { Length: > 0 } account
            ? $"account:{account}"
            : $"address:{GetNetwork(context.Connection.RemoteIpAddress)}";

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken ct)
    {
        var response = context.HttpContext.Response;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds));
            response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        // Same names as the errors written by ExceptionHandlingMiddleware.
        await response.WriteAsJsonAsync(
            new
            {
                Code = "TOO_MANY_REQUESTS",
                Message = "Too many requests, try again in a moment.",
                TraceId = context.HttpContext.TraceIdentifier,
            },
            new System.Text.Json.JsonSerializerOptions(),
            ct);
    }
}
