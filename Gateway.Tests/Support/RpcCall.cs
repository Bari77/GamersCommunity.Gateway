using GamersCommunity.Core.Rabbit;
using Newtonsoft.Json;

namespace Gateway.Tests.Support;

public sealed record RpcCall(string Queue, string Payload)
{
    /// <summary>
    /// Reads the payload the way Core consumers do (Newtonsoft), to prove both sides still agree.
    /// </summary>
    public BusMessage Message => JsonConvert.DeserializeObject<BusMessage>(Payload)!;
}
