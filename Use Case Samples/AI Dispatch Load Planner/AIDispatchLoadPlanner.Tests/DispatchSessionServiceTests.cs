using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using Microsoft.Extensions.Time.Testing;

namespace AIDispatchLoadPlanner.Tests;

public class DispatchSessionServiceTests
{
    private static DispatchSessionService Planned(TimeProvider? time = null)
    {
        var s = TestData.NewSession(time);
        Assert.True(s.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed())).IsSuccess);
        return s;
    }

    private static VehicleLoadPlan Vp(DispatchSessionService s, string id) => s.Plan!.VehiclePlans.Single(v => v.VehicleId == id);

    [Fact]
    public void Initialize_LoadsSeed_WithNoPlan()
    {
        var s = TestData.NewSession();
        Assert.Null(s.Plan);
        Assert.Equal(20, s.Session.Packages.Count);
        Assert.Equal(4, s.Session.Vehicles.Count);
        Assert.Empty(s.Session.Pinned);
    }

    [Fact]
    public void ApplySuggestion_MarksAllAssignmentsAiSuggested()
    {
        var s = Planned();
        Assert.All(s.Plan!.Assignments, a => Assert.Equal(AssignmentOrigin.AiSuggested, a.Origin));
        Assert.Equal(PlanState.SuggestedPlanReady, s.Plan.PlanState);
        Assert.Empty(s.Session.Pinned);
    }

    [Fact]
    public void Reassign_ToEligibleVehicle_RecalculatesBothVehicles_AndPins()
    {
        var s = Planned();
        var before = Vp(s, "VH-01").UsedWeightLb;
        var untouched = Vp(s, "VH-02");

        Assert.True(s.Reassign("PKG-1006", "VH-04").IsSuccess);

        Assert.Equal(before - 85, Vp(s, "VH-01").UsedWeightLb);
        Assert.Equal(85, Vp(s, "VH-04").UsedWeightLb);
        Assert.Same(untouched, Vp(s, "VH-02"));
        var moved = s.Plan!.Assignments.Single(a => a.PackageId == "PKG-1006");
        Assert.Equal(AssignmentOrigin.DispatcherModified, moved.Origin);
        Assert.Equal(1, moved.StopSequence);
        Assert.Equal(PlanState.ReadyForApproval, s.Plan.PlanState);
        Assert.True(s.Session.Pinned.ContainsKey("PKG-1006"));
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, Vp(s, "VH-01").Assignments.Select(a => a.StopSequence));
    }

    [Fact]
    public void Reassign_ToIneligibleVehicle_IsRejected_AndPlanUnchanged()
    {
        var s = Planned();
        var before = s.Plan;
        var r = s.Reassign("PKG-1001", "VH-02");   // R1 package to an R2-only van
        Assert.False(r.IsSuccess);
        Assert.NotEmpty(r.Errors);
        Assert.Same(before, s.Plan);
        Assert.Empty(s.Session.Pinned);
        Assert.False(s.Reassign("PKG-1008", "VH-04").IsSuccess);  // refrigerated to a non-refrigerated van
    }

    [Fact]
    public void Reassign_UnknownIds_Fail()
    {
        var s = Planned();
        Assert.False(s.Reassign("PKG-9999", "VH-01").IsSuccess);
        Assert.False(s.Reassign("PKG-1001", "VH-99").IsSuccess);
    }

    [Fact]
    public void Reassign_ToSameVehicle_IsNoOp()
    {
        var s = Planned();
        var before = s.Plan;
        Assert.True(s.Reassign("PKG-1001", "VH-01").IsSuccess);
        Assert.Same(before, s.Plan);
    }

    [Fact]
    public void Reassign_PastCapacity_IsAllowedButBlocksApproval()
    {
        var s = Planned();
        foreach (var id in new[] { "PKG-1006", "PKG-1003", "PKG-1001", "PKG-1012", "PKG-1007" })
            Assert.True(s.Reassign(id, "VH-04").IsSuccess);
        Assert.Equal(CapacityState.Blocked, Vp(s, "VH-04").CapacityState);
        Assert.Equal(PlanState.DispatcherModified, s.Plan!.PlanState);
        Assert.False(s.Approve(Guid.NewGuid()).IsSuccess);
    }

    [Fact]
    public void MoveStop_ToLastBreaksExpressDeadline_AndMovingBackFixesIt()
    {
        var s = Planned();
        Assert.True(s.MoveStop("PKG-1010", 7).IsSuccess);
        Assert.Contains(s.Plan!.Alerts, a => a.Id == "express-late:PKG-1010" && a.IsBlocking);
        Assert.Equal(PlanState.DispatcherModified, s.Plan.PlanState);
        Assert.False(s.Plan.Assignments.Single(a => a.PackageId == "PKG-1010").StopSequence != 7);
        Assert.All(Vp(s, "VH-02").Assignments, a => Assert.Equal(AssignmentOrigin.DispatcherModified, a.Origin));

        Assert.True(s.MoveStop("PKG-1010", 1).IsSuccess);
        Assert.DoesNotContain(s.Plan.Alerts, a => a.IsBlocking);
        Assert.Equal(PlanState.ReadyForApproval, s.Plan.PlanState);
    }

    [Fact]
    public void MoveStop_RejectsBadPositionsAndNonRoutePackages()
    {
        var s = Planned();
        Assert.False(s.MoveStop("PKG-1010", 0).IsSuccess);
        Assert.False(s.MoveStop("PKG-1010", 8).IsSuccess);
        Assert.True(s.Defer("PKG-1001", "Hold").IsSuccess);
        Assert.False(s.MoveStop("PKG-1001", 1).IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Defer_RequiresReason(string? reason)
    {
        var s = Planned();
        var before = s.Plan;
        Assert.False(s.Defer("PKG-1001", reason).IsSuccess);
        Assert.Same(before, s.Plan);
    }

    [Fact]
    public void Defer_RemovesFromCapacityAndRoute_AndRecordsReason()
    {
        var s = Planned();
        Assert.True(s.Defer("PKG-1001", "  Customer closed  ").IsSuccess);
        var a = s.Plan!.Assignments.Single(x => x.PackageId == "PKG-1001");
        Assert.Equal(AssignmentStatus.FutureDispatch, a.Status);
        Assert.Equal("Customer closed", a.FutureDispatchReason);
        Assert.Null(a.VehicleId);
        Assert.Equal(0, a.StopSequence);
        Assert.Single(s.Plan.FutureDispatch);
        Assert.Equal(6, Vp(s, "VH-01").Assignments.Count);
        Assert.Equal(PlanState.ReadyForApproval, s.Plan.PlanState);
        Assert.True(s.Approve(Guid.NewGuid()).IsSuccess);
    }

    [Fact]
    public void Reassign_BringsDeferredShipmentBack_AndClearsReason()
    {
        var s = Planned();
        s.Defer("PKG-1001", "Hold");
        Assert.True(s.Reassign("PKG-1001", "VH-04").IsSuccess);
        var a = s.Plan!.Assignments.Single(x => x.PackageId == "PKG-1001");
        Assert.Equal(AssignmentStatus.Assigned, a.Status);
        Assert.Null(a.FutureDispatchReason);
        Assert.Equal("VH-04", a.VehicleId);
    }

    [Fact]
    public void Pinned_ChangesSurviveRegeneration()
    {
        var s = Planned();
        s.Reassign("PKG-1006", "VH-04");
        s.Defer("PKG-1001", "Hold");

        Assert.True(s.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed())).IsSuccess);

        Assert.Equal("VH-04", s.Plan!.Assignments.Single(a => a.PackageId == "PKG-1006").VehicleId);
        Assert.Equal(AssignmentStatus.FutureDispatch, s.Plan.Assignments.Single(a => a.PackageId == "PKG-1001").Status);
        Assert.Equal("Hold", s.Plan.Assignments.Single(a => a.PackageId == "PKG-1001").FutureDispatchReason);
        Assert.NotEqual(PlanState.SuggestedPlanReady, s.Plan.PlanState);
        Assert.Equal(20, s.Plan.Assignments.Count);
    }

    [Fact]
    public void Approve_Succeeds_StampsTimeAndIdAndLocksPlan()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2025, 3, 3, 9, 0, 0, TimeSpan.Zero));
        var s = Planned(clock);
        var id = Guid.NewGuid();
        Assert.True(s.Approve(id).IsSuccess);
        Assert.Equal(PlanState.Approved, s.Plan!.PlanState);
        Assert.True(s.Plan.IsReadOnly);
        Assert.Equal(id, s.Plan.ApprovalId);
        Assert.Equal(clock.GetUtcNow(), s.Plan.ApprovedAt);
    }

    [Fact]
    public void Approve_DuplicateWithSameId_IsNoOp_DifferentIdRejected()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2025, 3, 3, 9, 0, 0, TimeSpan.Zero));
        var s = Planned(clock);
        var id = Guid.NewGuid();
        s.Approve(id);
        var approvedAt = s.Plan!.ApprovedAt;
        var raised = 0;
        s.Changed += (_, _) => raised++;
        clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True(s.Approve(id).IsSuccess);
        Assert.Equal(approvedAt, s.Plan.ApprovedAt);
        Assert.Equal(0, raised);
        Assert.False(s.Approve(Guid.NewGuid()).IsSuccess);
    }

    [Fact]
    public void Approve_WithBlockers_Fails_AndPlanStaysEditable()
    {
        var s = Planned();
        s.MoveStop("PKG-1010", 7);
        var r = s.Approve(Guid.NewGuid());
        Assert.False(r.IsSuccess);
        Assert.NotEqual(PlanState.Approved, s.Plan!.PlanState);
        Assert.Null(s.Plan.ApprovalId);
        Assert.True(s.MoveStop("PKG-1010", 1).IsSuccess);
    }

    [Fact]
    public void Approve_WithoutPlan_Fails()
        => Assert.False(TestData.NewSession().Approve(Guid.NewGuid()).IsSuccess);

    [Fact]
    public void ApprovedPlan_IsReadOnly()
    {
        var s = Planned();
        s.Approve(Guid.NewGuid());
        Assert.False(s.Reassign("PKG-1006", "VH-04").IsSuccess);
        Assert.False(s.MoveStop("PKG-1010", 2).IsSuccess);
        Assert.False(s.Defer("PKG-1001", "x").IsSuccess);
        Assert.False(s.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed())).IsSuccess);
    }

    [Fact]
    public void Changes_WithoutPlan_Fail()
    {
        var s = TestData.NewSession();
        Assert.False(s.Reassign("PKG-1001", "VH-01").IsSuccess);
        Assert.False(s.Defer("PKG-1001", "x").IsSuccess);
        Assert.False(s.MoveStop("PKG-1001", 1).IsSuccess);
    }

    [Fact]
    public void Reset_RestoresSeedAndClearsEverything_AndRaisesChanged()
    {
        var s = Planned();
        s.Reassign("PKG-1006", "VH-04");
        s.Approve(Guid.NewGuid());
        s.Session.SearchText = "x";
        s.Session.LastAiError = "boom";
        var raised = 0;
        s.Changed += (_, _) => raised++;

        s.Reset();

        Assert.Null(s.Plan);
        Assert.Empty(s.Session.Pinned);
        Assert.Equal("", s.Session.SearchText);
        Assert.Null(s.Session.LastAiError);
        Assert.Equal(20, s.Session.Packages.Count);
        Assert.Equal(4, s.Session.Vehicles.Count);
        Assert.Equal(1, raised);
        Assert.True(s.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed())).IsSuccess);
        Assert.Equal(PlanState.SuggestedPlanReady, s.Plan!.PlanState);
    }

    [Fact]
    public void Changed_IsRaisedForEachSuccessfulEdit_NotForFailures()
    {
        var s = Planned();
        var raised = 0;
        s.Changed += (_, _) => raised++;
        s.Reassign("PKG-1001", "VH-02");   // rejected
        Assert.Equal(0, raised);
        s.Reassign("PKG-1001", "VH-04");
        s.Defer("PKG-1003", "Hold");
        Assert.Equal(2, raised);
    }
}
