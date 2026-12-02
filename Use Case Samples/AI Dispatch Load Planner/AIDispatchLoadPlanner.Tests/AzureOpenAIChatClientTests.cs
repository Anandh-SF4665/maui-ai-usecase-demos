using System.Net;
using AIDispatchLoadPlanner.Services.Ai;

namespace AIDispatchLoadPlanner.Tests;

public class AzureOpenAIChatClientTests
{
    private const string Secret = "super-secret-key-123";

    private static async Task<AiConfigurationService> Configured()
    {
        var cfg = new AiConfigurationService(new InMemorySecretStore());
        await cfg.SaveAsync("https://x.example.com/openai/v1", Secret, "dep-1");
        return cfg;
    }

    private static AzureOpenAIChatClient Client(StubHandler handler, AiConfigurationService cfg, TimeSpan? timeout = null) =>
        new(new HttpClient(handler), cfg, timeout);

    [Fact]
    public async Task MissingCredentials_ReturnsFailure_WithoutCallingTheService()
    {
        var handler = StubHandler.Json("{}");
        var result = await Client(handler, new AiConfigurationService(new InMemorySecretStore()))
            .CompleteJsonAsync("s", "u", CancellationToken.None);
        Assert.Equal(AiFailureKind.MissingCredentials, result.Failure!.Kind);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task Success_ReturnsAssistantContent_AndSendsExpectedRequest()
    {
        var handler = StubHandler.Json("""{"choices":[{"message":{"content":"{\"a\":1}"}}]}""");
        var result = await Client(handler, await Configured()).CompleteJsonAsync("sys", "usr", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("{\"a\":1}", result.Value);
        Assert.Equal("https://x.example.com/openai/v1/chat/completions", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal(Secret, handler.LastRequest.Headers.GetValues("api-key").Single());
        Assert.Null(handler.LastRequest.Headers.Authorization);
        Assert.Contains("\"model\":\"dep-1\"", handler.LastBody);
        Assert.Contains("json_object", handler.LastBody);
    }

    [Fact]
    public async Task HttpError_ReportsStatus_AndDoesNotLeakTheKey()
    {
        var handler = StubHandler.Json("{\"error\":\"nope\"}", HttpStatusCode.InternalServerError);
        var result = await Client(handler, await Configured()).CompleteJsonAsync("s", "u", CancellationToken.None);
        Assert.Equal(AiFailureKind.HttpError, result.Failure!.Kind);
        Assert.Equal(500, result.Failure.HttpStatus);
        Assert.DoesNotContain(Secret, result.Failure.Message);
    }

    [Fact]
    public async Task NetworkFailure_MapsToNetworkError()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("boom " + Secret));
        var result = await Client(handler, await Configured()).CompleteJsonAsync("s", "u", CancellationToken.None);
        Assert.Equal(AiFailureKind.NetworkError, result.Failure!.Kind);
        Assert.DoesNotContain(Secret, result.Failure.Message);
    }

    [Fact]
    public async Task SlowService_MapsToTimeout()
    {
        var handler = new StubHandler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new HttpResponseMessage(); });
        var result = await Client(handler, await Configured(), TimeSpan.FromMilliseconds(50))
            .CompleteJsonAsync("s", "u", CancellationToken.None);
        Assert.Equal(AiFailureKind.Timeout, result.Failure!.Kind);
    }

    [Fact]
    public async Task CallerCancellation_MapsToCancelled()
    {
        using var cts = new CancellationTokenSource();
        var handler = new StubHandler(async (_, ct) => { cts.Cancel(); await Task.Delay(Timeout.Infinite, ct); return new HttpResponseMessage(); });
        var result = await Client(handler, await Configured()).CompleteJsonAsync("s", "u", cts.Token);
        Assert.Equal(AiFailureKind.Cancelled, result.Failure!.Kind);
    }

    [Theory]
    [InlineData("""{"choices":[]}""", InvalidReason.EmptyResponse)]
    [InlineData("""{"choices":[{"message":{"content":""}}]}""", InvalidReason.EmptyResponse)]
    [InlineData("""{"nothing":true}""", InvalidReason.EmptyResponse)]
    [InlineData("<html>not json</html>", InvalidReason.MalformedJson)]
    public async Task UnusableBodies_AreInvalidResponses(string body, InvalidReason reason)
    {
        var result = await Client(StubHandler.Json(body), await Configured()).CompleteJsonAsync("s", "u", CancellationToken.None);
        Assert.Equal(AiFailureKind.InvalidResponse, result.Failure!.Kind);
        Assert.Equal(reason, result.Failure.Reason);
    }
}
