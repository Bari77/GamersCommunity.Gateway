using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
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

    /// <summary>
    /// Connects, then waits until the hub has run <c>OnConnectedAsync</c> (where it joins its groups).
    /// The handshake completes before the server calls <c>OnConnectedAsync</c>, so a message sent to a
    /// group right after <see cref="HubConnection.StartAsync"/> could otherwise be lost. The server reads
    /// invocations only once <c>OnConnectedAsync</c> has returned, so the answer to one proves it ran.
    /// </summary>
    public async Task StartAsync()
    {
        await _connection.StartAsync();
        try
        {
            await _connection.InvokeAsync("__ready");
        }
        catch (HubException)
        {
            // Expected: the hub has no such method; the error answer is all that is needed.
        }
    }

    public async Task<JsonElement> ReceiveAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        return await _messages.Reader.ReadAsync(timeout.Token);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
