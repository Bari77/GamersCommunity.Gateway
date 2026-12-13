using System.Runtime.CompilerServices;
using Gateway.Configuration;
using Microsoft.Extensions.Configuration;

namespace Gateway.Tests.Routing;

/// <summary>
/// Reads the routing tables shipped with the Gateway, through the same configuration binder as <c>Program</c>.
/// </summary>
internal static class RoutingFiles
{
    public static GatewayRoutingSettings Load(string fileName)
    {
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(GatewayDirectory(), fileName), optional: false)
            .Build()
            .GetSection("GatewayRouting")
            .Get<GatewayRoutingSettings>();

        return settings ?? throw new InvalidOperationException($"{fileName} has no GatewayRouting section.");
    }

    public static IEnumerable<string> Describe(GatewayRoutingSettings settings) =>
        from ms in settings.Microservices
        from resource in ms.Resources
        from action in resource.Actions.Select(a => (ActionRoute?)a).DefaultIfEmpty()
        let scope = action?.Scope ?? resource.Scope ?? ms.Scope
        orderby ms.Id, resource.Name, action?.Name
        select $"{ms.Id}[{ms.Queue}] {resource.Type} {resource.Name}.{action?.Name ?? "*"} {scope}";

    private static string GatewayDirectory([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "Gateway"));
}
