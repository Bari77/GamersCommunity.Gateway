using GamersCommunity.Core.Enums;
using Gateway.Configuration;
using Gateway.Validators;

namespace Gateway.Tests.Routing;

public class GatewayRoutingValidatorTests
{
    [Fact]
    public void Accepts_a_consistent_table() => Assert.True(Validate(Microservice("a"), Microservice("b")).Succeeded);

    [Fact]
    public void Refuses_a_missing_configuration()
    {
        var result = new GatewayRoutingValidator().Validate(null, null!);

        Assert.True(result.Failed);
        Assert.Contains("missing", result.FailureMessage);
    }

    [Fact]
    public void Refuses_duplicate_microservices() =>
        AssertFails("Duplicate microservice Id detected: 'A'", Microservice("a"), Microservice("A"));

    [Fact]
    public void Refuses_an_empty_microservice_id() =>
        AssertFails("A microservice has an empty or null Id.", Microservice(" "));

    [Fact]
    public void Refuses_a_missing_queue() =>
        AssertFails("Microservice 'a' has no defined queue.", Microservice("a", queue: " "));

    [Fact]
    public void Refuses_duplicate_resources() =>
        AssertFails("Duplicate resource 'users' found in microservice 'a'.", Microservice("a", "q", Resource("Users"), Resource("users")));

    [Fact]
    public void Refuses_an_empty_resource_name() =>
        AssertFails("Microservice 'a' contains a resource with an empty name.", Microservice("a", "q", Resource("")));

    [Fact]
    public void Refuses_duplicate_actions() =>
        AssertFails("Duplicate action 'list' found in resource 'Users' (microservice 'a').", Microservice("a", "q", Resource("Users", "List", "list")));

    [Fact]
    public void Refuses_an_unnamed_action() =>
        AssertFails("Resource 'Users' in microservice 'a' contains an unnamed action.", Microservice("a", "q", Resource("Users", " ")));

    private static void AssertFails(string expected, params MicroserviceRoute[] microservices)
    {
        var result = Validate(microservices);

        Assert.True(result.Failed);
        Assert.Contains($" - {expected}", result.FailureMessage);
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(params MicroserviceRoute[] microservices) =>
        new GatewayRoutingValidator().Validate(null, new GatewayRoutingSettings { Microservices = [.. microservices] });

    private static MicroserviceRoute Microservice(string id, string queue = "q", params ResourceRoute[] resources) =>
        new() { Id = id, Queue = queue, Resources = [.. resources] };

    private static ResourceRoute Resource(string name, params string[] actions) =>
        new() { Name = name, Type = BusServiceTypeEnum.DATA, Actions = [.. actions.Select(a => new ActionRoute { Name = a })] };
}
