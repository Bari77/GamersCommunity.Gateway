using GamersCommunity.Core.Rabbit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests.Support;

/// <summary>
/// Gateway whose realtime worker listens on a real broker.
/// </summary>
public sealed class BrokerGatewayFactory : GatewayFactory
{
    /// <summary>
    /// Gateways share one realtime queue: two running at once would take each other's events.
    /// </summary>
    public const string Collection = "Broker";

    public static RabbitMQSettings Broker => new()
    {
        Hostname = RabbitFactAttribute.Host ?? throw new InvalidOperationException("RABBITMQ_TEST_HOST is required in CI."),
        Username = RabbitFactAttribute.Username,
        Password = RabbitFactAttribute.Password,
        Timeout = 10,
    };

    protected override bool RunRealtimeWorker => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.PostConfigure<RabbitMQSettings>(settings =>
        {
            settings.Hostname = Broker.Hostname;
            settings.Username = Broker.Username;
            settings.Password = Broker.Password;
        }));
    }
}
