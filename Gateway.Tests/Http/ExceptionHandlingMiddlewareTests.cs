using System.Text.Json;
using GamersCommunity.Core.Exceptions;
using Gateway.Middlewares;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Gateway.Tests.Http;

public class ExceptionHandlingMiddlewareTests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Testing", true)]
    [InlineData("Docker", false)]
    public async Task Stack_trace_is_only_returned_to_developers(string environment, bool expected)
    {
        var (context, json) = await InvokeAsync(environment, new InvalidOperationException("boom"));

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("An unexpected error occurred.", json!.RootElement.GetProperty("Message").GetString());
        Assert.Equal(expected, json.RootElement.GetProperty("Exception").ValueKind == JsonValueKind.String);
    }

    [Fact]
    public async Task Controlled_errors_never_return_a_stack_trace()
    {
        var (context, json) = await InvokeAsync("Development", new NotFoundException("MISSING", "Gone."));

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Equal("MISSING", json!.RootElement.GetProperty("Code").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("Exception").ValueKind);
    }

    [Theory]
    [InlineData(true, StatusCodes.Status200OK)]
    [InlineData(false, StatusCodes.Status500InternalServerError)]
    public async Task Only_a_request_aborted_by_the_client_is_silent(bool aborted, int status)
    {
        var (context, json) = await InvokeAsync("Docker", new OperationCanceledException(), aborted);

        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal(aborted, json is null);
    }

    private static async Task<(HttpContext Context, JsonDocument? Json)> InvokeAsync(
        string environment, Exception exception, bool aborted = false)
    {
        var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(aborted) };
        context.Response.Body = body;

        await new ExceptionHandlingMiddleware(_ => throw exception, new HostEnvironment(environment)).InvokeAsync(context);

        return (context, body.Length == 0 ? null : JsonDocument.Parse(body.ToArray()));
    }

    private sealed class HostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "Gateway";

        public string ContentRootPath { get; set; } = "";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
