using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Gateway.Tests.Support;

/// <summary>
/// SignalR client connected to the in-memory Gateway, recording the messages of one hub method.
/// </summary>
public sealed class HubClient : IAsyncDisposable
{
    private readonly HubConnection _connection;
    private readonly Channel<JsonElement> _messages = Channel.CreateUnbounded<JsonElement>();

    public HubClient(GatewayFactory factory, string path, string method)
    {
        _connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.ClientOptions.BaseAddress, path), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        _connection.On<JsonElement>(method, payload => _messages.Writer.TryWrite(payload));
    }

    public Task StartAsync() => _connection.StartAsync();

    public async Task<JsonElement> ReceiveAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        return await _messages.Reader.ReadAsync(timeout.Token);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
