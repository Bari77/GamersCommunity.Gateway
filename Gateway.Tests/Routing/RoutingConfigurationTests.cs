using GamersCommunity.Core.Enums;
using Gateway.Core;
using Gateway.Validators;
using Microsoft.Extensions.Options;
using Serilog.Core;

namespace Gateway.Tests.Routing;

public class RoutingConfigurationTests
{
    public static TheoryData<string> Files =>
        ["appsettings.Development.json", "appsettings.Docker.json", "appsettings.LocalDocker.json"];

    [Theory]
    [MemberData(nameof(Files))]
    public void Shipped_routing_table_is_valid(string file)
    {
        var settings = RoutingFiles.Load(file);

        Assert.True(new GatewayRoutingValidator().Validate(null, settings).Succeeded);
        // Games register themselves at runtime: naming one here would bring back a dependency on it.
        Assert.Equal("platform", Assert.Single(settings.Microservices).Id);
        Assert.All(settings.Microservices, m => Assert.NotEmpty(m.Resources));
    }

    [Theory]
    [InlineData("appsettings.Docker.json")]
    [InlineData("appsettings.LocalDocker.json")]
    public void Every_environment_exposes_the_same_routes(string file) =>
        Assert.Equal(
            RoutingFiles.Describe(RoutingFiles.Load("appsettings.Development.json")),
            RoutingFiles.Describe(RoutingFiles.Load(file)));

    [Theory]
    [MemberData(nameof(Files))]
    public void Data_writes_are_never_public(string file)
    {
        var settings = RoutingFiles.Load(file);
        var router = new GatewayRouter(Options.Create(settings), new GameRouteRegistry(Options.Create(settings), Logger.None));

        var publicWrites =
            from ms in settings.Microservices
            from resource in ms.Resources
            from action in new[] { "Create", "Update", "Delete" }
            where resource.Type == BusServiceTypeEnum.DATA && router.IsPublic(ms.Id, resource.Name, action)
            select $"{ms.Id}/{resource.Name}/{action}";

        Assert.Empty(publicWrites);
    }
}
