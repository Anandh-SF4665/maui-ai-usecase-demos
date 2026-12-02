using System.Text.Json;
using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Ai;

namespace AIDispatchLoadPlanner.Tests;

public class DispatchPlanningServiceTests
{
    private static readonly SeedData Seed = TestData.Seed();

    private static (DispatchSessionService Session, FakeChatCompletionClient Client, DispatchPlanningService Service) Arrange()
    {
        var session = TestData.NewSession();
        var client = new FakeChatCompletionClient();
        return (session, client, new DispatchPlanningService(client));
    }

    private static string ValidJson() => AiTestData.ResponseJson(AiTestData.Typical(Seed));

    [Fact]
    public async Task Success_ReturnsValidatedSuggestion_AndSendsOnlyApprovedVehicles()
    {
        var (session, client, service) = Arrange();
        client.Enqueue(ValidJson());

        var result = await service.GenerateAsync(PlanningTask.Initial, session.Session);

        Assert.True(result.IsSuccess);
        Assert.Equal(20, result.Value!.Assignments.Count);
        var call = Assert.Single(client.Calls);
        Assert.Equal(PlanningPrompts.PlanSystem, call.System);
        using var doc = JsonDocument.Parse(call.User);
        var allowed = doc.RootElement.GetProperty("packages").EnumerateArray()
            .ToDictionary(p => p.GetProperty("id").GetString()!,
                p => p.GetProperty("allowedVehicleIds").EnumerateArray().Select(e => e.GetString()).ToList());
        Assert.Equal(new[] { "VH-02" }, allowed["PKG-1008"]);
        Assert.DoesNotContain("VH-01", allowed["PKG-1008"]);
    }

    [Fact]
    public async Task Success_DoesNotMutateTheSession_UntilTheCallerApplies()
    {
        var (session, client, service) = Arrange();
        client.Enqueue(ValidJson());

        var result = await service.GenerateAsync(PlanningTask.Initial, session.Session);

        Assert.Null(session.Plan);
        var applied = session.ApplySuggestion(result.Value!.Assignments);
        Assert.True(applied.IsSuccess);
        Assert.Equal(PlanState.SuggestedPlanReady, session.Plan!.PlanState);
    }

    [Theory]
    [InlineData(AiFailureKind.MissingCredentials)]
    [InlineData(AiFailureKind.NetworkError)]
    [InlineData(AiFailureKind.Timeout)]
    [InlineData(AiFailureKind.HttpError)]
    [InlineData(AiFailureKind.Cancelled)]
    public async Task ClientFailures_PropagateWithoutChangingSessionOrPlan(AiFailureKind kind)
    {
        var (session, client, service) = Arrange();
        session.ApplySuggestion(TestData.TypicalSuggestion(Seed));
        session.Reassign("PKG-1001", "VH-04");
        var planBefore = session.Plan;
        var pinnedBefore = session.Session.Pinned.Keys.ToList();
        client.Enqueue(AiResult<string>.Fail(kind, "failed", kind == AiFailureKind.HttpError ? 503 : null));

        var result = await service.GenerateAsync(PlanningTask.Alternative, session.Session);

        Assert.False(result.IsSuccess);
        Assert.Equal(kind, result.Failure!.Kind);
        Assert.Null(result.Value);
        Assert.Same(planBefore, session.Plan);
        Assert.Equal(pinnedBefore, session.Session.Pinned.Keys);
    }

    [Fact]
    public async Task InvalidResponse_IsRejected_AndNothingIsFabricated()
    {
        var (session, client, service) = Arrange();
        var bad = AiTestData.ResponseJson(AiTestData.Typical(Seed).Select(i => i.Pkg == "PKG-1008" ? (i.Pkg, "VH-01", 99) : i));
        client.Enqueue(bad);

        var result = await service.GenerateAsync(PlanningTask.Initial, session.Session);

        Assert.Equal(AiFailureKind.InvalidResponse, result.Failure!.Kind);
        Assert.Equal(InvalidReason.IneligibleVehicle, result.Failure.Reason);
        Assert.Null(result.Value);
        Assert.Null(session.Plan);
    }

    [Fact]
    public async Task MalformedPayload_IsRejected()
    {
        var (session, client, service) = Arrange();
        client.Enqueue("I'm sorry, I can't do that.");
        var result = await service.GenerateAsync(PlanningTask.Initial, session.Session);
        Assert.Equal(InvalidReason.MalformedJson, result.Failure!.Reason);
    }

    [Fact]
    public async Task Alternative_SendsTheCurrentPlanToAvoid_AndPinnedChangesAsConstraints()
    {
        var (session, client, service) = Arrange();
        session.ApplySuggestion(TestData.TypicalSuggestion(Seed));
        session.Reassign("PKG-1001", "VH-04");
        client.Enqueue(ValidJson());

        await service.GenerateAsync(PlanningTask.Alternative, session.Session);

        using var doc = JsonDocument.Parse(client.Calls[0].User);
        Assert.Equal("alternative", doc.RootElement.GetProperty("task").GetString());
        Assert.Equal(20, doc.RootElement.GetProperty("avoidPlan").GetArrayLength());
        var pinned = Assert.Single(doc.RootElement.GetProperty("pinned").EnumerateArray());
        Assert.Equal("PKG-1001", pinned.GetProperty("packageId").GetString());
        Assert.Equal("VH-04", pinned.GetProperty("vehicleId").GetString());
    }

    [Fact]
    public async Task Alternative_ThatMovesAPinnedShipment_IsRejected()
    {
        var (session, client, service) = Arrange();
        session.ApplySuggestion(TestData.TypicalSuggestion(Seed));
        session.Reassign("PKG-1001", "VH-04");
        client.Enqueue(ValidJson()); // puts PKG-1001 back on VH-01

        var result = await service.GenerateAsync(PlanningTask.Alternative, session.Session);

        Assert.Equal(InvalidReason.PinnedChanged, result.Failure!.Reason);
        Assert.Equal("VH-04", session.Plan!.Assignments.Single(a => a.PackageId == "PKG-1001").VehicleId);
    }

    [Fact]
    public async Task NothingToPlan_FailsWithoutCallingAi()
    {
        var (session, client, service) = Arrange();
        session.Session.Packages.Clear();
        var result = await service.GenerateAsync(PlanningTask.Initial, session.Session);
        Assert.False(result.IsSuccess);
        Assert.Empty(client.Calls);
    }

    [Fact]
    public async Task Explain_ReturnsSanitisedText_AndSendsOnlyProvidedFacts()
    {
        var (_, client, service) = Arrange();
        client.Enqueue("{\"explanation\":\"Fits the West route and stays under capacity.\"}");

        var result = await service.ExplainAsync(new ConsiderationFacts("PKG-1001", "VH-01", new[] { "Route R1 matches", "Utilization 85%" }));

        Assert.Equal("Fits the West route and stays under capacity.", result.Value);
        Assert.Equal(PlanningPrompts.ExplainSystem, client.Calls[0].System);
        Assert.Contains("Utilization 85%", client.Calls[0].User);
    }

    [Fact]
    public async Task Explain_Failure_ReturnsNoText()
    {
        var (_, client, service) = Arrange();
        client.Enqueue(AiResult<string>.Fail(AiFailureKind.Timeout, "slow"));
        var result = await service.ExplainAsync(new ConsiderationFacts("PKG-1001", "VH-01", new[] { "x" }));
        Assert.Equal(AiFailureKind.Timeout, result.Failure!.Kind);
        Assert.Null(result.Value);
    }

    [Fact]
    public void AppSources_NeverReferenceTheFakeClient()
    {
        var appDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AIDispatchLoadPlanner"));
        Assert.True(Directory.Exists(appDir), appDir);
        var offenders = Directory.EnumerateFiles(appDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("FakeChatCompletionClient"))
            .ToList();
        Assert.Empty(offenders);
    }
}
