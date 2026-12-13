using System.Collections.Concurrent;
using GamersCommunity.Core.Rabbit;

namespace Gateway.Tests.Support;

public sealed class FakeRabbitRpcClient : IRabbitRpcClient
{
    public ConcurrentQueue<RpcCall> Calls { get; } = new();

    public Func<RpcCall, string> Reply { get; set; } = _ => "null";

    public HashSet<string> ActiveQueues { get; } = [];

    public RpcCall SingleCall => Assert.Single(Calls);

    public Task<string> CallAsync(string queue, string payload, CancellationToken ct = default)
    {
        var call = new RpcCall(queue, payload);
        Calls.Enqueue(call);
        return Task.FromResult(Reply(call));
    }

    public Task<bool> HasActiveConsumerAsync(string queue, CancellationToken ct = default) =>
        Task.FromResult(ActiveQueues.Contains(queue));
}
