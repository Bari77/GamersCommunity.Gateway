using GamersCommunity.Core.Events;
using GamersCommunity.Core.Logging;
using GamersCommunity.Core.Rabbit;
using GamersCommunity.Core.Serialization;
using GamersCommunity.Core.Telemetry;
using Gateway.Configuration;
using Gateway.Endpoints;
using Gateway.Health;
using Gateway.Hubs;
using Gateway.Middlewares;
using Gateway.Realtime;
using Gateway.Security;
using Gateway.Validators;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Serilog;

namespace APIGateway;

public class Program
{
    public static async Task Main(string[] args)
    {
        Console.Title = "Gateway";

        var builder = WebApplication.CreateBuilder(args);

        try
        {
            #region Initialize app settings

            #region Options

            builder.Services.AddOptions<LoggerSettings>().Bind(builder.Configuration.GetSection("LoggerSettings")).ValidateOnStart();
            var loggerSettings = builder.Configuration.GetSection("LoggerSettings").Get<LoggerSettings>() ?? new LoggerSettings();

            builder.Services.AddOptions<RabbitMQSettings>().Bind(builder.Configuration.GetSection("RabbitMQ")).ValidateOnStart();

            builder.Services.AddOptions<AppSettings>()
                .Bind(builder.Configuration.GetSection("AppSettings"))
                .Validate(s => s.Auth.HasValidSigningKey(), "AppSettings:Auth:SigningKey must have at least 32 bytes.")
                .Validate(s => s.RateLimit.IsValid(), "AppSettings:RateLimit needs values above zero.")
                .ValidateOnStart();
            var appSettings = builder.Configuration.GetSection("AppSettings").Get<AppSettings>()!;

            builder.Services.AddOptions<GatewayRoutingSettings>().Bind(builder.Configuration.GetSection("GatewayRouting")).ValidateOnStart();
            builder.Services.AddSingleton<IValidateOptions<GatewayRoutingSettings>, GatewayRoutingValidator>();

            #endregion

            #region Other

            builder.Services.Configure<ForwardedHeadersOptions>(o =>
            {
                o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

                // Behind the reverse proxy the Gateway is reachable only on the container network: trust its headers,
                // otherwise every client shares the proxy's address and the rate limiter throttles them together.
                if (builder.Configuration.GetValue<bool>("ForwardedHeaders:TrustAllProxies"))
                {
                    o.KnownIPNetworks.Clear();
                    o.KnownProxies.Clear();
                }
            });

            #endregion

            #endregion

            #region Init Logger

            Logger.Initialize(loggerSettings, "Gateway", builder.Environment, builder.Configuration);
            // Clear all default logging providers, if you need to print in console,
            // http headers or DB queries, comment this line
            builder.Logging.ClearProviders();
            builder.Services.AddGamersCommunityTelemetry(builder.Configuration, builder.Environment);

            #endregion

            Log.Information("Starting ...");

            builder.Services.AddGatewayAuthentication();
            builder.Services.AddGatewayRateLimiting();
            builder.Services.AddSignalR().AddJsonProtocol((options) =>
            {
                options.PayloadSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
            });
            builder.Services.AddHostedService<RealtimeEventsWorker>();
            builder.Services.AddSingleton<IIntegrationEventPublisher, RabbitIntegrationEventPublisher>();
            builder.Services.AddHostedService<GameAnnouncementsSubscriber>();
            builder.Services.AddHostedService<GameCatalogSubscriber>();

            builder.Services.AddHealthChecks().AddCheck<MicroservicesHealthCheck>("microservices");
            builder.Services.AddGatewayServices();

            builder.Services.AddCors(options =>
            {
                options.AddPolicy("cors_policy", p => p
                    .WithOrigins(appSettings.AllowedOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials());
            });

            var app = builder.Build();

            app.UseMiddleware<ExceptionHandlingMiddleware>();

            // TLS ends at the reverse proxy: the Gateway itself only speaks HTTP (:5000 locally, :8080 in its image).
            app.UseForwardedHeaders();

            app.UseCors("cors_policy");

            app.UseAuthentication();

            // After authentication: the limit is counted per account.
            app.UseRateLimiter();
            app.UseAuthorization();

            app.MapAuthEndpoints();
            app.MapGatewayEndpoints();
            app.MapHub<MessengerHub>("/hubs/messenger");
            app.MapHub<LfgHub>("/hubs/lfg");

            Log.Information($"Started in {builder.Environment.EnvironmentName} environment...");

            app.Lifetime.ApplicationStopping.Register(() => Log.Information("Stopping ..."));

            await app.RunAsync();
        }
        catch (HostAbortedException ex)
        {
            Log.Fatal(ex, "Aborted.");
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Terminated unexpectedly.");
        }
        finally
        {
            Log.Information("Stoped ...");
        }
    }
}
