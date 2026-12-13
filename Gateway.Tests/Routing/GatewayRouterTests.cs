using GamersCommunity.Core.Enums;
using GamersCommunity.Core.Exceptions;
using Gateway.Configuration;
using Gateway.Core;
using Gateway.Enums;
using Microsoft.Extensions.Options;
using Serilog.Core;

namespace Gateway.Tests.Routing;

public class GatewayRouterTests
{
    private readonly GatewayRouter _router = CreateRouter(new GatewayRoutingSettings
    {
        Microservices =
        [
            new MicroserviceRoute
            {
                Id = "closed",
                Queue = "closed_queue",
                Resources =
                [
                    new ResourceRoute { Name = "Inherits", Type = BusServiceTypeEnum.DATA },
                    new ResourceRoute
                    {
                        Name = "Mixed",
                        Type = BusServiceTypeEnum.INFRA,
                        Scope = AccessScope.Public,
                        Actions =
                        [
                            new ActionRoute { Name = "Open" },
                            new ActionRoute { Name = "Secret", Scope = AccessScope.Private },
                        ],
                    },
                ],
            },
            new MicroserviceRoute
            {
                Id = "open",
                Queue = "open_queue",
                Scope = AccessScope.Public,
                Resources = [new ResourceRoute { Name = "Inherits", Type = BusServiceTypeEnum.DATA }],
            },
        ],
    });

    [Theory]
    [InlineData("closed", "Inherits", "List", false)]
    [InlineData("open", "Inherits", "List", true)]
    [InlineData("OPEN", "inherits", null, true)]
    [InlineData("closed", "Mixed", "Open", true)]
    [InlineData("closed", "Mixed", "secret", false)]
    [InlineData("closed", "Mixed", "Undeclared", true)]
    [InlineData("closed", "Mixed", "", true)]
    [InlineData("open", "Unknown", "List", false)]
    [InlineData("unknown", "Inherits", "List", false)]
    public void Scope_is_inherited_from_action_then_resource_then_microservice(
        string ms, string resource, string? action, bool expected) =>
        Assert.Equal(expected, _router.IsPublic(ms, resource, action));

    [Theory]
    [InlineData("closed", "Inherits", "Anything", true)]
    [InlineData("closed", "Mixed", "OPEN", true)]
    [InlineData("closed", "Mixed", "Undeclared", false)]
    [InlineData("closed", "Unknown", "Open", false)]
    public void Declared_actions_restrict_a_resource(string ms, string resource, string action, bool expected) =>
        Assert.Equal(expected, _router.IsActionAllowed(ms, resource, action));

    [Fact]
    public void Resolves_queue_type_and_resource_ignoring_case()
    {
        Assert.Equal(["closed", "open"], _router.GetRegisteredMicroservices());
        Assert.Equal("closed_queue", _router.ResolveQueue("CLOSED"));
        Assert.Equal(BusServiceTypeEnum.INFRA, _router.ResolveType("Closed", "mixed"));
        Assert.True(_router.IsResourceAllowed("closed", "MIXED"));
        Assert.False(_router.IsResourceAllowed("open", "Mixed"));
    }

    [Fact]
    public void Unknown_targets_are_not_found()
    {
        Assert.Equal("Microservice not found.", Assert.Throws<NotFoundException>(() => _router.ResolveQueue("nope")).Message);
        Assert.Throws<NotFoundException>(() => _router.IsResourceAllowed("nope", "Mixed"));
        Assert.Equal("Resource not found.", Assert.Throws<NotFoundException>(() => _router.ResolveType("closed", "nope")).Message);
    }

    private static GatewayRouter CreateRouter(GatewayRoutingSettings settings)
    {
        var options = Options.Create(settings);
        return new GatewayRouter(options, new GameRouteRegistry(options, Logger.None));
    }
}
