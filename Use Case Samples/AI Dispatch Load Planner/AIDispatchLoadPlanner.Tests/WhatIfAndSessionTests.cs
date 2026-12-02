using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

public class WhatIfAndSessionTests
{
    private static DispatchSessionService TypicalSession()
    {
        var session = TestData.NewSession();
        Assert.True(session.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed())).IsSuccess);
        return session;
    }

    private static VehicleLoadPlan Vp(DispatchSessionService s, string id) => s.Plan!.VehiclePlans.Single(v => v.VehicleId == id);

    [Fact]
    public void ReassignOptions_ListOnlyEligibleVehicles_ExcludingTheCurrentOne()
    {
        var s = TypicalSession();
        var options = s.GetReassignOptions("PKG-1001");
        Assert.Equal(new[] { "VH-04" }, options.Select(o => o.Vehicle.Id));
        var option = options.Single();
        Assert.Equal(CapacityState.Normal, option.CapacityAfter);
        Assert.Equal(42d * 100 / 250, option.UtilizationAfterPercent, 6);
        Assert.NotNull(option.EtaAfter);
        Assert.Equal("Serves R1, R2", option.RouteText);
        Assert.Equal("No special capability needed", option.CapabilityText);
    }

    [Theory]
    [InlineData("PKG-1008")]
    [InlineData("PKG-1014")]
    public void ReassignOptions_AreEmpty_WhenOnlyOneVehicleIsEligible(string packageId) =>
        Assert.Empty(TypicalSession().GetReassignOptions(packageId));

    [Fact]
    public void ReassignOptions_ReportBlockingImpact_OnAnOverloadedVehicle()
    {
        var s = TypicalSession();
        foreach (var id in new[] { "PKG-1006", "PKG-1003", "PKG-1001", "PKG-1012" }) Assert.True(s.Reassign(id, "VH-04").IsSuccess);
        var option = s.GetReassignOptions("PKG-1007").Single(o => o.Vehicle.Id == "VH-04");
        Assert.Equal(CapacityState.Blocked, option.CapacityAfter);
        Assert.True(option.WouldCreateBlockingIssue);
        Assert.Equal(PlanState.ReadyForApproval, s.Plan!.PlanState);
    }

    [Fact]
    public void ReassignOptions_DoNotChangeThePlan()
    {
        var s = TypicalSession();
        var before = s.Plan;
        s.GetReassignOptions("PKG-1001");
        Assert.Same(before, s.Plan);
    }

    [Fact]
    public void ReassignOptions_ForAFutureDispatchShipment_ListEveryEligibleVehicleWithoutEtaChange()
    {
        var s = TypicalSession();
        Assert.True(s.Defer("PKG-1001", "Customer closed").IsSuccess);
        var options = s.GetReassignOptions("PKG-1001");
        Assert.Equal(new[] { "VH-01", "VH-04" }, options.Select(o => o.Vehicle.Id).OrderBy(x => x));
        Assert.All(options, o => Assert.Null(o.EtaChangeMinutes));
    }

    [Fact]
    public void Reassign_RecalculatesBothVehicles_AndPinsTheMove()
    {
        var s = TypicalSession();
        var before01 = Vp(s, "VH-01").UtilizationPercent;
        Assert.True(s.Reassign("PKG-1001", "VH-04").IsSuccess);

        Assert.True(Vp(s, "VH-01").UtilizationPercent < before01);
        Assert.Equal(42d * 100 / 250, Vp(s, "VH-04").UtilizationPercent, 6);
        Assert.True(s.Plan!.Assignments.Single(a => a.PackageId == "PKG-1001").IsPinned);
        Assert.Equal(PlanState.ReadyForApproval, s.Plan.PlanState);
    }

    [Fact]
    public void Reorder_SetsTheWholeStopOrder_WithOneRecalculation()
    {
        var s = TypicalSession();
        var original = Vp(s, "VH-02").Assignments.Select(a => a.PackageId).ToList();
        var reversed = original.AsEnumerable().Reverse().ToList();

        Assert.True(s.Reorder("VH-02", reversed).IsSuccess);
        Assert.Equal(reversed, Vp(s, "VH-02").Assignments.Select(a => a.PackageId));
        Assert.All(Vp(s, "VH-02").Assignments, a => Assert.True(a.IsPinned));
        Assert.Equal(PlanState.DispatcherModified, s.Plan!.PlanState); // reversed order makes Express PKG-1010 late
    }

    [Fact]
    public void Reorder_CanMakeAnExpressShipmentLate_AndBlockApproval()
    {
        var s = TypicalSession();
        var order = Vp(s, "VH-02").Assignments.Select(a => a.PackageId).Where(id => id != "PKG-1010").Append("PKG-1010").ToList();
        Assert.True(s.Reorder("VH-02", order).IsSuccess);
        Assert.Contains(s.Plan!.Alerts, a => a.Id == "express-late:PKG-1010" && a.IsBlocking);
        Assert.False(s.Approve(Guid.NewGuid()).IsSuccess);
    }

    [Fact]
    public void Reorder_WithTheSameOrder_ChangesNothingAndPinsNothing()
    {
        var s = TypicalSession();
        var order = Vp(s, "VH-02").Assignments.Select(a => a.PackageId).ToList();
        Assert.True(s.Reorder("VH-02", order).IsSuccess);
        Assert.DoesNotContain(s.Plan!.Assignments, a => a.IsPinned);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("foreign")]
    public void Reorder_RejectsAnInvalidList_AndKeepsThePlan(string kind)
    {
        var s = TypicalSession();
        var order = Vp(s, "VH-02").Assignments.Select(a => a.PackageId).ToList();
        var bad = kind switch
        {
            "missing" => order.Skip(1).ToList(),
            "duplicate" => order.Skip(1).Append(order[1]).ToList(),
            _ => order.Skip(1).Append("PKG-1001").ToList()
        };
        var before = s.Plan;
        Assert.False(s.Reorder("VH-02", bad).IsSuccess);
        Assert.Same(before, s.Plan);
    }

    [Fact]
    public void UndoDefer_ReturnsTheShipmentToItsPreviousVehicle()
    {
        var s = TypicalSession();
        Assert.True(s.Defer("PKG-1001", "Customer closed").IsSuccess);
        Assert.Equal(AssignmentStatus.FutureDispatch, s.Plan!.Assignments.Single(a => a.PackageId == "PKG-1001").Status);

        Assert.True(s.UndoDefer("PKG-1001").IsSuccess);
        var back = s.Plan.Assignments.Single(a => a.PackageId == "PKG-1001");
        Assert.Equal(AssignmentStatus.Assigned, back.Status);
        Assert.Equal("VH-01", back.VehicleId);
        Assert.Null(back.FutureDispatchReason);
    }

    [Fact]
    public void UndoDefer_RejectsAShipmentThatIsNotDeferred()
    {
        var s = TypicalSession();
        Assert.False(s.UndoDefer("PKG-1001").IsSuccess);
    }

    [Fact]
    public void Defer_RemovesTheShipmentFromCapacityAndStopOrder()
    {
        var s = TypicalSession();
        var stopsBefore = Vp(s, "VH-01").Assignments.Count;
        Assert.True(s.Defer("PKG-1006", "Waiting for pallet").IsSuccess);
        Assert.Equal(stopsBefore - 1, Vp(s, "VH-01").Assignments.Count);
        Assert.Equal(272d - 85, Vp(s, "VH-01").UsedWeightLb);
        Assert.Equal(Enumerable.Range(1, stopsBefore - 1), Vp(s, "VH-01").Assignments.Select(a => a.StopSequence));
    }

    [Fact]
    public void PreviewSuggestion_OfTheSamePlan_IsIdentical_AndDoesNotChangeAnything()
    {
        var s = TypicalSession();
        var before = s.Plan;
        var preview = s.PreviewSuggestion(TestData.TypicalSuggestion(TestData.Seed())).Value!;
        Assert.True(preview.IsIdentical);
        Assert.Same(before, s.Plan);
    }

    [Fact]
    public void PreviewSuggestion_ListsChanges_AndNeverTouchesPinnedShipments()
    {
        var s = TypicalSession();
        Assert.True(s.Reassign("PKG-1001", "VH-04").IsSuccess);
        var before = s.Plan;

        var typical = TestData.TypicalSuggestion(TestData.Seed());
        var suggestion = typical.Select(a => a.PackageId == "PKG-1003" ? a with { VehicleId = "VH-04", StopSequence = 1 } : a).ToList();
        var preview = s.PreviewSuggestion(suggestion).Value!;

        Assert.Contains(preview.Changes, c => c.PackageId == "PKG-1003" && c.ToVehicleId == "VH-04");
        Assert.DoesNotContain(preview.Changes, c => c.PackageId == "PKG-1001");
        Assert.Equal("VH-04", preview.ResultingPlan.Assignments.Single(a => a.PackageId == "PKG-1001").VehicleId);
        Assert.Same(before, s.Plan);
    }

    [Fact]
    public void PreviewSuggestion_ThenApply_ProducesThePreviewedPlan()
    {
        var s = TypicalSession();
        var suggestion = TestData.TypicalSuggestion(TestData.Seed())
            .Select(a => a.PackageId == "PKG-1003" ? a with { VehicleId = "VH-04", StopSequence = 1 } : a).ToList();
        var preview = s.PreviewSuggestion(suggestion).Value!;
        Assert.True(s.ApplySuggestion(suggestion).IsSuccess);
        Assert.Equal(
            preview.ResultingPlan.Assignments.Select(a => (a.PackageId, a.VehicleId, a.StopSequence)),
            s.Plan!.Assignments.Select(a => (a.PackageId, a.VehicleId, a.StopSequence)));
    }

    [Fact]
    public void PreviewSuggestion_IsRejected_OnAnApprovedPlan()
    {
        var s = TypicalSession();
        Assert.True(s.Approve(Guid.NewGuid()).IsSuccess);
        Assert.False(s.PreviewSuggestion(TestData.TypicalSuggestion(TestData.Seed())).IsSuccess);
    }
}
