using System.Net.Http.Headers;
using GamersCommunity.Core.Rabbit;
using Gateway.Abstractions;
using Gateway.Realtime;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Gateway.Tests.Support;

/// <summary>
/// Boots the real Gateway (<c>Program</c>, <c>appsettings.Docker.json</c>, middleware, auth, SignalR)
/// in memory. Only the edges are replaced: the RabbitMQ RPC client and the Google token check.
/// </summary>
public class GatewayFactory : WebApplicationFactory<APIGateway.Program>
{
    public const string AllowedOrigin = "http://localhost:4200";

    public GatewayFactory()
    {
        ClientOptions.BaseAddress = new Uri("https://localhost");
        ClientOptions.AllowAutoRedirect = false;
    }

    public FakeRabbitRpcClient Rpc { get; } = new();

    protected virtual bool RunRealtimeWorker => false;

    public HttpClient CreateClient(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Docker");
        builder.UseSetting("AppSettings:Auth:SigningKey", TestTokens.SigningKey);

        // The Docker settings leave the origins to the deployment; the tests stand for one front.
        builder.UseSetting("AppSettings:AllowedOrigins:0", AllowedOrigin);
        builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IRabbitRpcClient>(Rpc));
            services.Replace(ServiceDescriptor.Singleton<IGoogleTokenVerifier>(new FakeGoogleTokenVerifier()));

            if (!RunRealtimeWorker)
            {
                foreach (var worker in new[] { typeof(RealtimeEventsWorker), typeof(GameAnnouncementsSubscriber), typeof(GameCatalogSubscriber) })
                    services.Remove(services.Single(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == worker));
            }
        });
    }
}
