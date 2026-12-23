using System.Net;
using System.Text;
using System.Text.Json;
using GamersCommunity.Core.Enums;
using GamersCommunity.Core.Exceptions;
using Gateway.Configuration;
using Gateway.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Gateway.Tests.Http;

public sealed class GatewayEndpointsTests : IDisposable
{
    private const string PublicId = "7d1f1b1e-6c0f-4c55-9d11-0a6f0f1f2a3b";

    private readonly GatewayFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("GET", "/api/platform/Friends", "List", null, null, false)]
    [InlineData("GET", "/api/platform/Friends/42", "Get", 42, null, false)]
    [InlineData("GET", "/api/platform/Friends/" + PublicId, "Get", null, PublicId, false)]
    [InlineData("PUT", "/api/platform/Friends/42", "Update", 42, null, true)]
    [InlineData("PUT", "/api/platform/Friends/" + PublicId, "Update", null, PublicId, true)]
    [InlineData("POST", "/api/platform/Users/actions/Touch", "Touch", null, null, true)]
    [InlineData("POST", "/api/platform/Users/42/actions/Touch", "Touch", 42, null, true)]
    [InlineData("POST", "/api/platform/Users/" + PublicId + "/actions/Touch", "Touch", null, PublicId, true)]
    public async Task Forwards_the_request_as_a_bus_message(
        string method, string url, string action, int? id, string? publicId, bool hasBody)
    {
        const string body = """{"nickname":"Éowyn","note":"a \"quoted\" value"}""";
        _factory.Rpc.Reply = _ => """{"publicId":"abc","title":"Été"}""";
        using var client = _factory.CreateClient(TestTokens.Create());
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (hasBody)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("""{"publicId":"abc","title":"Été"}""", await response.Content.ReadAsStringAsync());

        var call = _factory.Rpc.SingleCall;
        Assert.Equal("platform_queue", call.Queue);
        Assert.Equal(BusServiceTypeEnum.DATA, call.Message.Type);
        Assert.Equal(url.Split('/')[3], call.Message.Resource);
        Assert.Equal(action, call.Message.Action);
        Assert.Equal(id, call.Message.Id);
        Assert.Equal(publicId is null ? null : Guid.Parse(publicId), call.Message.PublicId);
        Assert.Equal(hasBody ? body : null, call.Message.Data);
    }

    [Theory]
    [InlineData("/api/platform/Friends/42", 42, null)]
    [InlineData("/api/platform/Friends/" + PublicId, null, PublicId)]
    public async Task Delete_answers_no_content(string url, int? id, string? publicId)
    {
        using var client = _factory.CreateClient(TestTokens.Create());

        using var response = await client.DeleteAsync(url);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var message = _factory.Rpc.SingleCall.Message;
        Assert.Equal("Delete", message.Action);
        Assert.Equal(id, message.Id);
        Assert.Equal(publicId is null ? null : Guid.Parse(publicId), message.PublicId);
    }

    [Theory]
    [InlineData("""{"publicId":"abc","id":12}""", "abc")]
    [InlineData("""{"id":12}""", "12")]
    [InlineData("""{"id":"twelve"}""", "twelve")]
    [InlineData("12", "12")]
    [InlineData("\"abc\"", "abc")]
    [InlineData(PublicId, PublicId)]
    [InlineData("""{"title":"no id"}""", null)]
    [InlineData("", null)]
    public async Task Create_answers_created_with_the_resource_location(string reply, string? createdId)
    {
        _factory.Rpc.Reply = _ => reply;
        using var client = _factory.CreateClient(TestTokens.Create());

        using var response = await client.PostAsync("/api/platform/Friends", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Create", _factory.Rpc.SingleCall.Message.Action);
        Assert.Equal(
            createdId is null ? null : $"/api/platform/Friends/{createdId}",
            response.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData("", "null")]
    [InlineData("  ", "null")]
    [InlineData(" [1,2] ", "[1,2]")]
    [InlineData("true", "true")]
    [InlineData("\"hello\"", "\"hello\"")]
    [InlineData("\"{\\\"a\\\":1}\"", "{\"a\":1}")]
    [InlineData("\"\\\"{\\\\\\\"a\\\\\\\":1}\\\"\"", "{\"a\":1}")]
    [InlineData("not json", "\"not json\"")]
    public async Task Always_answers_valid_json(string reply, string expected)
    {
        _factory.Rpc.Reply = _ => reply;
        using var client = _factory.CreateClient(token: null);

        var body = await client.GetStringAsync("/api/platform/Countries");

        Assert.Equal(expected, body);
        using var parsed = JsonDocument.Parse(body);
    }

    [Fact]
    public async Task Unknown_microservice_is_not_found()
    {
        using var client = _factory.CreateClient(TestTokens.Create());

        using var response = await client.GetAsync("/api/nope/Friends");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_factory.Rpc.Calls);
    }

    [Theory]
    [InlineData("GET", "/api/platform/Nope")]
    [InlineData("GET", "/api/platform/Nope/1")]
    [InlineData("GET", "/api/platform/Nope/" + PublicId)]
    [InlineData("POST", "/api/platform/Nope")]
    [InlineData("PUT", "/api/platform/Nope/1")]
    [InlineData("PUT", "/api/platform/Nope/" + PublicId)]
    [InlineData("DELETE", "/api/platform/Nope/1")]
    [InlineData("DELETE", "/api/platform/Nope/" + PublicId)]
    [InlineData("POST", "/api/platform/Nope/actions/Touch")]
    [InlineData("POST", "/api/platform/Nope/1/actions/Touch")]
    [InlineData("POST", "/api/platform/Nope/" + PublicId + "/actions/Touch")]
    [InlineData("DELETE", "/api/platform/Countries/1")]
    [InlineData("POST", "/api/platform/GameTypes")]
    [InlineData("POST", "/api/platform/Users/actions/Sanctions")]
    [InlineData("POST", "/api/platform/Users/1/actions/Sanctions")]
    [InlineData("POST", "/api/platform/Users/" + PublicId + "/actions/Sanctions")]
    public async Task Undeclared_resources_and_bus_only_actions_never_reach_the_bus(string method, string url)
    {
        using var client = _factory.CreateClient(TestTokens.Create());
        using var request = new HttpRequestMessage(new HttpMethod(method), url);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(_factory.Rpc.Calls);
    }

    [Fact]
    public async Task Application_errors_keep_their_status_and_code()
    {
        _factory.Rpc.Reply = _ => throw new ServiceUnavailableException("UNAVAILABLE", "No consumer.");
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync("/api/platform/Countries");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("UNAVAILABLE", json.RootElement.GetProperty("Code").GetString());
        Assert.Equal("No consumer.", json.RootElement.GetProperty("Message").GetString());
        var traceId = json.RootElement.GetProperty("TraceId").GetString();
        Assert.False(string.IsNullOrEmpty(traceId));
        Assert.Equal(traceId, Assert.Single(response.Headers.GetValues("Trace-Id")));
    }

    [Theory]
    [InlineData(400, false, HttpStatusCode.BadRequest)]
    [InlineData(403, false, HttpStatusCode.Forbidden)]
    [InlineData(404, false, HttpStatusCode.NotFound)]
    [InlineData(401, false, HttpStatusCode.Unauthorized)]
    [InlineData(401, true, HttpStatusCode.Forbidden)]
    public async Task Microservice_refusals_keep_their_status(int refused, bool signedIn, HttpStatusCode expected)
    {
        _factory.Rpc.Reply = _ => throw new RpcException("REFUSED", "Not allowed.", null, refused);
        using var client = _factory.CreateClient(signedIn ? TestTokens.Create() : null);

        using var response = await client.GetAsync("/api/platform/Countries");

        Assert.Equal(expected, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("REFUSED", json.RootElement.GetProperty("Code").GetString());
        Assert.Equal("Not allowed.", json.RootElement.GetProperty("Message").GetString());
    }

    [Fact]
    public async Task Microservice_failures_are_forwarded_with_their_code_only()
    {
        _factory.Rpc.Reply = _ => throw new RpcException("MS_ERROR", "Oops", "at Some.Internal.Method()");
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync("/api/platform/Countries");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Internal.Method", json.RootElement.GetProperty("Message").GetString());
        Assert.Equal("MS_ERROR", json.RootElement.GetProperty("Code").GetString());
    }

    [Fact]
    public async Task Unexpected_errors_do_not_leak_details()
    {
        _factory.Rpc.Reply = _ => throw new InvalidOperationException("secret connection string");
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync("/api/platform/Countries");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret", body);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("ERROR", json.RootElement.GetProperty("Code").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("Exception").ValueKind);
    }

    [Fact]
    public async Task Availability_lists_every_microservice()
    {
        _factory.Rpc.ActiveQueues.Add("platform_queue");
        using var client = _factory.CreateClient(token: null);

        using var json = JsonDocument.Parse(await client.GetStringAsync("/api/gateway/availability"));

        var items = json.RootElement.GetProperty("items").EnumerateArray()
            .ToDictionary(i => i.GetProperty("id").GetString()!, i => i.GetProperty("available").GetBoolean());
        var configured = _factory.Services.GetRequiredService<IOptions<GatewayRoutingSettings>>().Value.Microservices;
        Assert.Equal(configured.Select(m => m.Id).Order(), items.Keys.Order());
        Assert.Equal("platform", Assert.Single(items, i => i.Value).Key);
    }

    [Fact]
    public async Task Tells_its_version_to_signed_in_readers_only()
    {
        using var anonymous = _factory.CreateClient(token: null);
        using var signedIn = _factory.CreateClient(TestTokens.Create());

        using var refused = await anonymous.GetAsync("/api/gateway/version");
        using var json = JsonDocument.Parse(await signedIn.GetStringAsync("/api/gateway/version"));

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal(GamersCommunity.Core.Hosting.ServiceVersion.Current, json.RootElement.GetProperty("version").GetString());
    }

    [Theory]
    [InlineData("""{"status":2,"db":2}""", HttpStatusCode.OK, "Healthy", "Healthy")]
    [InlineData("""{"status":"Healthy","db":"Degraded"}""", HttpStatusCode.OK, "Healthy", "Degraded")]
    [InlineData("""{"status":0,"db":0}""", HttpStatusCode.ServiceUnavailable, "Unhealthy", "Unhealthy")]
    [InlineData("not json", HttpStatusCode.ServiceUnavailable, "Unhealthy", null)]
    public async Task Health_aggregates_the_microservices(
        string reply, HttpStatusCode status, string overall, string? db)
    {
        _factory.Rpc.Reply = _ => reply;
        using var client = _factory.CreateClient(token: null);

        using var response = await client.GetAsync("/api/health");

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(overall, json.RootElement.GetProperty("Status").GetString());
        var check = Assert.Single(json.RootElement.GetProperty("Checks").EnumerateArray());
        Assert.Equal("microservices", check.GetProperty("Name").GetString());
        var platform = check.GetProperty("Data").GetProperty("platform");
        Assert.Equal(overall, platform.GetProperty("Status").GetString());
        Assert.Equal(db, platform.GetProperty("Db").GetString());
        Assert.Single(_factory.Rpc.Calls);
        Assert.All(_factory.Rpc.Calls, call =>
        {
            Assert.Equal(BusServiceTypeEnum.INFRA, call.Message.Type);
            Assert.Equal("Health", call.Message.Resource);
            Assert.Equal("Check", call.Message.Action);
        });
    }
}
