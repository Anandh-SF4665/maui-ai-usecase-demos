using System.Net;
using System.Text.Json;
using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Ai;

namespace AIDispatchLoadPlanner.Tests;

/// <summary>Test double for the model. Lives only in the test project: the app never ships canned AI output.</summary>
internal sealed class FakeChatCompletionClient : IChatCompletionClient
{
    private readonly Queue<AiResult<string>> _responses = new();
    public List<(string System, string User)> Calls { get; } = new();

    public FakeChatCompletionClient Enqueue(string json) { _responses.Enqueue(AiResult<string>.Success(json)); return this; }
    public FakeChatCompletionClient Enqueue(AiResult<string> result) { _responses.Enqueue(result); return this; }

    public Task<AiResult<string>> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken)
    {
        Calls.Add((systemPrompt, userPrompt));
        return Task.FromResult(_responses.Count > 0
            ? _responses.Dequeue()
            : AiResult<string>.Fail(AiFailureKind.NetworkError, "No canned response queued."));
    }
}

internal sealed class InMemorySecretStore : ISecretStore
{
    public Dictionary<string, string> Values { get; } = new();
    public bool Throws { get; set; }

    public Task<string?> GetAsync(string key) =>
        Throws ? throw new InvalidOperationException("store unavailable") : Task.FromResult(Values.GetValueOrDefault(key));
    public Task SetAsync(string key, string value) =>
        Throws ? throw new InvalidOperationException("store unavailable") : Task.Run(() => Values[key] = value);
    public void Remove(string key) => Values.Remove(key);
}

internal sealed class StubHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
    public int CallCount { get; private set; }
    public HttpRequestMessage? LastRequest { get; private set; }
    public string? LastBody { get; private set; }

    public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;

    public static StubHandler Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CallCount++;
        LastRequest = request;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return await _send(request, cancellationToken);
    }
}

internal static class AiTestData
{
    public static PlanningRequest Request(PlanningTask task = PlanningTask.Initial, SeedData? seed = null,
        IEnumerable<ShipmentAssignment>? pinned = null)
    {
        seed ??= TestData.Seed();
        return new PlanningRequestBuilder().Build(task, seed.Packages, seed.Vehicles, seed.Timing,
            pinned ?? Array.Empty<ShipmentAssignment>());
    }

    public static List<(string Pkg, string Veh, int Seq)> Typical(SeedData seed) =>
        TestData.TypicalSuggestion(seed).Select(a => (a.PackageId, a.VehicleId!, a.StopSequence)).ToList();

    public static string ResponseJson(IEnumerable<(string Pkg, string Veh, int Seq)> items, object? alternatives = null, string summary = "ok",
        string consideration = "Route match.") =>
        JsonSerializer.Serialize(new
        {
            assignments = items.Select(i => new { packageId = i.Pkg, vehicleId = i.Veh, stopSequence = i.Seq, consideration }),
            alternatives = alternatives ?? Array.Empty<object>(),
            summary
        });
}
