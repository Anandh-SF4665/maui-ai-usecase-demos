using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services.Ai;

namespace AIDispatchLoadPlanner.Tests;

public class SuggestedPlanValidatorTests
{
    private static readonly SeedData Seed = TestData.Seed();
    private readonly SuggestedPlanValidator _validator = new();

    private AiResult<SuggestedPlan> Run(string? json, PlanningRequest? request = null) =>
        _validator.Validate(request ?? AiTestData.Request(), json);

    private static List<(string Pkg, string Veh, int Seq)> Typical() => AiTestData.Typical(Seed);

    private static void AssertInvalid(AiResult<SuggestedPlan> result, InvalidReason reason)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(AiFailureKind.InvalidResponse, result.Failure!.Kind);
        Assert.Equal(reason, result.Failure.Reason);
        Assert.Null(result.Value);
    }

    [Fact]
    public void ValidResponse_ProducesAiSuggestedAssignments()
    {
        var result = Run(AiTestData.ResponseJson(Typical(), summary: "  Balanced loads.  "));
        Assert.True(result.IsSuccess);
        var plan = result.Value!;
        Assert.Equal(20, plan.Assignments.Count);
        Assert.All(plan.Assignments, a =>
        {
            Assert.Equal(AssignmentOrigin.AiSuggested, a.Origin);
            Assert.Equal(AssignmentStatus.Assigned, a.Status);
            Assert.Equal("Route match.", a.ConsiderationText);
        });
        Assert.Equal("Balanced loads.", plan.Summary);
    }

    [Fact]
    public void ValidResponse_InCodeFences_IsAccepted() =>
        Assert.True(Run("```json\n" + AiTestData.ResponseJson(Typical()) + "\n```").IsSuccess);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("{\"assignments\": [")]
    public void MalformedOrEmpty_IsRejected(string? json) => AssertInvalid(Run(json), InvalidReason.MalformedJson);

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"assignments\": 5}")]
    public void WrongShape_IsRejected(string json) => AssertInvalid(Run(json), InvalidReason.SchemaViolation);

    [Fact]
    public void NonIntegerStopSequence_IsRejected() =>
        AssertInvalid(Run("{\"assignments\":[{\"packageId\":\"PKG-1001\",\"vehicleId\":\"VH-01\",\"stopSequence\":\"first\"}]}"),
            InvalidReason.SchemaViolation);

    [Fact]
    public void MissingVehicleId_IsRejected() =>
        AssertInvalid(Run("{\"assignments\":[{\"packageId\":\"PKG-1001\",\"stopSequence\":1}]}"), InvalidReason.SchemaViolation);

    [Fact]
    public void MissingPackage_IsRejected()
    {
        var items = Typical().Where(i => i.Pkg != "PKG-1001").ToList();
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.MissingPackage);
    }

    [Fact]
    public void DuplicatePackage_IsRejected()
    {
        var items = Typical();
        items.Add(("PKG-1001", "VH-04", 1));
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.DuplicatePackage);
    }

    [Fact]
    public void UnknownPackage_IsRejected()
    {
        var items = Typical();
        items.Add(("PKG-9999", "VH-01", 8));
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.UnknownPackage);
    }

    [Fact]
    public void UnknownVehicle_IsRejected()
    {
        var items = Typical().Select(i => i.Pkg == "PKG-1001" ? (i.Pkg, "VH-99", i.Seq) : i).ToList();
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.UnknownVehicle);
    }

    [Theory]
    [InlineData("PKG-1008", "VH-01")] // Refrigerated on a van without refrigeration, wrong route
    [InlineData("PKG-1014", "VH-04")] // Heavy on a van without a lift
    [InlineData("PKG-1001", "VH-02")] // R1 package on an R2-only vehicle
    public void IneligibleVehicle_IsRejected(string package, string vehicle)
    {
        var items = Typical().Select(i => i.Pkg == package ? (i.Pkg, vehicle, 99) : i).ToList();
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.IneligibleVehicle);
    }

    [Fact]
    public void GapInStopSequence_IsRejected()
    {
        var items = Typical().Select(i => i.Pkg == "PKG-1001" ? (i.Pkg, i.Veh, 50) : i).ToList();
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.NonContiguousSequence);
    }

    [Fact]
    public void DuplicateStopSequence_IsRejected()
    {
        var items = Typical().Select(i => i.Pkg == "PKG-1002" ? (i.Pkg, i.Veh, 1) : i).ToList();
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.NonContiguousSequence);
    }

    [Fact]
    public void SequenceStartingAtZero_IsRejected()
    {
        var items = Typical().Select(i => (i.Pkg, i.Veh, i.Seq - 1)).ToList();
        AssertInvalid(Run(AiTestData.ResponseJson(items)), InvalidReason.NonContiguousSequence);
    }

    [Fact]
    public void PinnedAssignmentMovedToAnotherVehicle_IsRejected()
    {
        var pinned = new ShipmentAssignment { PackageId = "PKG-1001", VehicleId = "VH-04", StopSequence = 1, Origin = AssignmentOrigin.DispatcherModified };
        var request = AiTestData.Request(pinned: new[] { pinned });
        // Typical plan keeps PKG-1001 on VH-01, ignoring the pin.
        AssertInvalid(Run(AiTestData.ResponseJson(Typical()), request), InvalidReason.PinnedChanged);
    }

    [Fact]
    public void PinnedAssignmentWithDifferentSequence_IsRejected()
    {
        var items = Typical();
        var current = items.Single(i => i.Pkg == "PKG-1001");
        var pinned = new ShipmentAssignment { PackageId = "PKG-1001", VehicleId = current.Veh, StopSequence = current.Seq + 1, Origin = AssignmentOrigin.DispatcherModified };
        var request = AiTestData.Request(pinned: new[] { pinned });
        AssertInvalid(Run(AiTestData.ResponseJson(items), request), InvalidReason.PinnedChanged);
    }

    [Fact]
    public void PinnedAssignmentKept_IsAccepted()
    {
        var items = Typical();
        var current = items.Single(i => i.Pkg == "PKG-1001");
        var pinned = new ShipmentAssignment { PackageId = "PKG-1001", VehicleId = current.Veh, StopSequence = current.Seq, Origin = AssignmentOrigin.DispatcherModified };
        Assert.True(Run(AiTestData.ResponseJson(items), AiTestData.Request(pinned: new[] { pinned })).IsSuccess);
    }

    [Fact]
    public void AssigningADeferredPackage_IsRejected()
    {
        var deferred = new ShipmentAssignment { PackageId = "PKG-1003", Status = AssignmentStatus.FutureDispatch, FutureDispatchReason = "later", Origin = AssignmentOrigin.DispatcherModified };
        var request = AiTestData.Request(pinned: new[] { deferred });
        AssertInvalid(Run(AiTestData.ResponseJson(Typical()), request), InvalidReason.DeferredPackageAssigned);
    }

    [Fact]
    public void OverlongConsideration_IsRejected() =>
        AssertInvalid(Run(AiTestData.ResponseJson(Typical(), consideration: new string('a', SuggestedPlanValidator.MaxTextLength + 1))),
            InvalidReason.TextTooLong);

    [Fact]
    public void ConsiderationAtTheLimit_IsAccepted() =>
        Assert.True(Run(AiTestData.ResponseJson(Typical(), consideration: new string('a', SuggestedPlanValidator.MaxTextLength))).IsSuccess);

    [Fact]
    public void OverlongSummary_IsRejected() =>
        AssertInvalid(Run(AiTestData.ResponseJson(Typical(), summary: new string('s', SuggestedPlanValidator.MaxSummaryLength + 1))),
            InvalidReason.TextTooLong);

    [Fact]
    public void ControlCharacters_AreStrippedFromText()
    {
        var result = Run(AiTestData.ResponseJson(Typical(), consideration: "Line one\nline\u0007 two"));
        Assert.Equal("Line one line two", result.Value!.Assignments[0].ConsiderationText);
    }

    [Fact]
    public void Alternatives_AreFiltered_NotTrusted()
    {
        var alternatives = new object[]
        {
            new { packageId = "PKG-1001", vehicleIds = new[] { "VH-04", "VH-02", "VH-99" }, reason = "Lighter load." },
            new { packageId = "PKG-1008", vehicleIds = new[] { "VH-01", "VH-03" }, reason = "Only ineligible." },
            new { packageId = "PKG-9999", vehicleIds = new[] { "VH-01" }, reason = "Unknown package." }
        };
        var result = Run(AiTestData.ResponseJson(Typical(), alternatives));

        Assert.True(result.IsSuccess);
        var alt = Assert.Single(result.Value!.Alternatives);
        Assert.Equal("PKG-1001", alt.PackageId);
        Assert.Equal(new[] { "VH-04" }, alt.VehicleIds);
    }

    [Fact]
    public void OverlongAlternativeReason_IsRejected()
    {
        var alternatives = new object[] { new { packageId = "PKG-1001", vehicleIds = new[] { "VH-04" }, reason = new string('r', 200) } };
        AssertInvalid(Run(AiTestData.ResponseJson(Typical(), alternatives)), InvalidReason.TextTooLong);
    }

    [Fact]
    public void Explanation_Valid_IsSanitised()
    {
        var result = _validator.ValidateExplanation("{\"explanation\":\"  Fits   the route.\\n\"}");
        Assert.Equal("Fits the route.", result.Value);
    }

    [Theory]
    [InlineData("nope", InvalidReason.MalformedJson)]
    [InlineData("{}", InvalidReason.SchemaViolation)]
    [InlineData("{\"explanation\":\"\"}", InvalidReason.SchemaViolation)]
    public void Explanation_Invalid_IsRejected(string json, InvalidReason reason)
    {
        var result = _validator.ValidateExplanation(json);
        Assert.False(result.IsSuccess);
        Assert.Equal(reason, result.Failure!.Reason);
    }

    [Fact]
    public void Explanation_TooLong_IsRejected()
    {
        var result = _validator.ValidateExplanation($"{{\"explanation\":\"{new string('e', SuggestedPlanValidator.MaxExplanationLength + 1)}\"}}");
        Assert.Equal(InvalidReason.TextTooLong, result.Failure!.Reason);
    }
}
