using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

public class PlanValidationServiceTests
{
    private static readonly SeedData Seed = TestData.Seed();
    private readonly PlanValidationService _svc = TestData.Validation();

    private DispatchPlan Build(IEnumerable<ShipmentAssignment> a) =>
        _svc.BuildPlan(Seed.Packages, Seed.Vehicles, a, Seed.Timing, DateTimeOffset.UnixEpoch);

    private static VehicleLoadPlan Vp(DispatchPlan p, string id) => p.VehiclePlans.Single(v => v.VehicleId == id);

    [Fact]
    public void TypicalPlan_HasFourVehiclePlans_AndNoBlockers()
    {
        var plan = Build(TestData.TypicalSuggestion(Seed));
        Assert.Equal(4, plan.VehiclePlans.Count);
        Assert.Equal(20, plan.Assignments.Count);
        Assert.Equal(0, plan.BlockingCount);
        Assert.Equal(PlanState.SuggestedPlanReady, plan.PlanState);
        Assert.True(_svc.CanApprove(plan));
    }

    [Fact]
    public void TypicalPlan_CapacityStatesMatchSpec()
    {
        var plan = Build(TestData.TypicalSuggestion(Seed));
        Assert.Equal(CapacityState.NearCapacity, Vp(plan, "VH-01").CapacityState);
        Assert.Equal(85, Vp(plan, "VH-01").UtilizationPercent, 6);
        Assert.Equal(CapacityState.Normal, Vp(plan, "VH-02").CapacityState);
        Assert.Equal(CapacityState.NearCapacity, Vp(plan, "VH-03").CapacityState);
        Assert.Equal(CapacityState.Normal, Vp(plan, "VH-04").CapacityState);
        Assert.Empty(Vp(plan, "VH-04").Assignments);
    }

    [Fact]
    public void TypicalPlan_VehiclePlanDetails()
    {
        var plan = Build(TestData.TypicalSuggestion(Seed));
        var vh01 = Vp(plan, "VH-01");
        Assert.Equal(new TimeSpan(7, 42, 0), vh01.LoadingCompleteTime);
        Assert.True(vh01.DepartureReady);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, vh01.Assignments.Select(a => a.StopSequence));
        Assert.Equal(2, vh01.CountsByType[PackageType.Express]);
        Assert.All(vh01.Assignments, a => Assert.NotNull(a.Eta));
        Assert.Equal(new TimeSpan(8, 12, 0), vh01.Assignments[0].Eta); // PKG-1005 at depth 12, departs 8:00
    }

    [Fact]
    public void MissingPackages_BecomeUnassigned_AndBlockApproval()
    {
        var plan = Build(TestData.TypicalSuggestion(Seed).Where(a => a.PackageId != "PKG-1001"));
        Assert.Equal(20, plan.Assignments.Count);
        Assert.Equal(AssignmentStatus.Unassigned, plan.Assignments.Single(a => a.PackageId == "PKG-1001").Status);
        Assert.Contains(plan.Alerts, a => a.Kind == AlertKind.Unassigned && a.PackageId == "PKG-1001" && a.IsBlocking);
        Assert.False(_svc.CanApprove(plan));
    }

    [Fact]
    public void UnknownPackagesAreDropped_UnknownVehicleBecomesUnassigned_DuplicatesCollapse()
    {
        var input = TestData.TypicalSuggestion(Seed).Where(a => a.PackageId != "PKG-1001").ToList();
        input.Add(new ShipmentAssignment { PackageId = "PKG-9999", VehicleId = "VH-01", StopSequence = 1 });
        input.Add(new ShipmentAssignment { PackageId = "PKG-1001", VehicleId = "VH-77", StopSequence = 1 });
        input.Add(new ShipmentAssignment { PackageId = "PKG-1001", VehicleId = "VH-01", StopSequence = 9 });
        var plan = Build(input);
        Assert.Equal(20, plan.Assignments.Count);
        Assert.DoesNotContain(plan.Assignments, a => a.PackageId == "PKG-9999");
        Assert.Equal(AssignmentStatus.Unassigned, plan.Assignments.Single(a => a.PackageId == "PKG-1001").Status);
    }

    [Fact]
    public void FutureDispatchWithoutReason_IsBlocking()
    {
        var input = TestData.TypicalSuggestion(Seed).Where(a => a.PackageId != "PKG-1001").ToList();
        input.Add(new ShipmentAssignment { PackageId = "PKG-1001", Status = AssignmentStatus.FutureDispatch, FutureDispatchReason = "  " });
        var plan = Build(input);
        Assert.Contains(plan.Alerts, a => a.Kind == AlertKind.FutureDispatchReason && a.IsBlocking);
        Assert.False(_svc.CanApprove(plan));

        input[^1] = input[^1] with { FutureDispatchReason = "Customer unavailable" };
        Assert.True(_svc.CanApprove(Build(input)));
    }

    [Fact]
    public void IneligibleAssignments_AreFlaggedByKind()
    {
        var input = TestData.TypicalSuggestion(Seed)
            .Select(a => a.PackageId switch
            {
                "PKG-1008" => a with { VehicleId = "VH-01" },   // refrigerated on a van without refrigeration, wrong route
                _ => a
            }).ToList();
        var plan = Build(input);
        Assert.Contains(plan.Alerts, a => a.Kind == AlertKind.Route && a.PackageId == "PKG-1008" && a.IsBlocking);
        Assert.Contains(plan.Alerts, a => a.Kind == AlertKind.Handling && a.PackageId == "PKG-1008" && a.IsBlocking);
        Assert.False(_svc.CanApprove(plan));
    }

    [Fact]
    public void OverCapacity_IsBlocking()
    {
        // All of R1 and R2's non-refrigerated packages on VH-04 (250 lb / 45 cu ft).
        var plan = Build(MoveAllFlexibleToVh04());
        var vh04 = Vp(plan, "VH-04");
        Assert.Equal(CapacityState.Blocked, vh04.CapacityState);
        Assert.Contains(plan.Alerts, a => a.Kind == AlertKind.Capacity && a.VehicleId == "VH-04" && a.IsBlocking);
        Assert.False(_svc.CanApprove(plan));
    }

    [Fact]
    public void DepartureReadiness_AlertWhenLoadingFinishesAfterDeparture()
    {
        var plan = Build(MoveAllFlexibleToVh04());
        // 12 packages: 5 standard (15) + 4 express (12) + 3 fragile (18) = 45 min, 7:15 -> 8:00, after 7:45.
        var vh04 = Vp(plan, "VH-04");
        Assert.Equal(new TimeSpan(8, 0, 0), vh04.LoadingCompleteTime);
        Assert.False(vh04.DepartureReady);
        Assert.Contains(plan.Alerts, a => a.Kind == AlertKind.Departure && a.VehicleId == "VH-04" && a.IsBlocking);
    }

    [Fact]
    public void ExpressLate_IsBlocking_AndAtRiskIsWarning()
    {
        var input = TestData.TypicalSuggestion(Seed).ToList();
        // Put PKG-1010 (deadline 10:00 AM) last on VH-02.
        var vh02 = input.Where(a => a.VehicleId == "VH-02").OrderBy(a => a.StopSequence).ToList();
        var reordered = vh02.Where(a => a.PackageId != "PKG-1010").Append(vh02.First(a => a.PackageId == "PKG-1010")).ToList();
        for (var i = 0; i < reordered.Count; i++) reordered[i] = reordered[i] with { StopSequence = i + 1 };
        var plan = Build(input.Where(a => a.VehicleId != "VH-02").Concat(reordered));
        var late = plan.Alerts.Single(a => a.Id == "express-late:PKG-1010");
        Assert.True(late.IsBlocking);
        Assert.Equal(AlertKind.Timing, late.Kind);
        Assert.Contains("PKG-1010", late.Message);
        Assert.Contains(plan.Assignments.Single(a => a.PackageId == "PKG-1010").AlertIds, id => id == late.Id);
        Assert.Equal(ExpressTiming.Late, plan.Assignments.Single(a => a.PackageId == "PKG-1010").ExpressTiming);
    }

    [Fact]
    public void ExpressAtRisk_IsWarning_AndDoesNotBlock()
    {
        var pkg = TestData.Package("PKG-0001", type: PackageType.Express, depth: 25, deadline: new TimeSpan(8, 30, 0));
        var veh = TestData.Vehicle(departure: new TimeSpan(8, 0, 0));
        var plan = _svc.BuildPlan(new[] { pkg }, new[] { veh },
            new[] { new ShipmentAssignment { PackageId = "PKG-0001", VehicleId = "VH-T", StopSequence = 1 } },
            new TimingConstants(), DateTimeOffset.UnixEpoch);
        Assert.Contains(plan.Alerts, a => a.Severity == AlertSeverity.Warning && a.PackageId == "PKG-0001");
        Assert.Equal(0, plan.BlockingCount);
        Assert.Equal(1, plan.WarningCount);
        Assert.True(_svc.CanApprove(plan));
    }

    [Fact]
    public void ShiftEnd_IsBlocking()
    {
        var pkg = TestData.Package("PKG-0001", depth: 10);
        var veh = TestData.Vehicle(departure: new TimeSpan(16, 55, 0));
        var timing = new TimingConstants { DockStart = new TimeSpan(7, 0, 0) };
        var plan = _svc.BuildPlan(new[] { pkg }, new[] { veh },
            new[] { new ShipmentAssignment { PackageId = "PKG-0001", VehicleId = "VH-T", StopSequence = 1 } },
            timing, DateTimeOffset.UnixEpoch);
        Assert.Contains(plan.Alerts, a => a.Id == "shift-end:VH-T" && a.IsBlocking);
    }

    [Fact]
    public void Recalculate_ReusesUnaffectedVehiclePlans_AndIsIdempotent()
    {
        var plan = Build(TestData.TypicalSuggestion(Seed));
        var moved = plan with
        {
            Assignments = plan.Assignments.Select(a => a.PackageId == "PKG-1001"
                ? a with { VehicleId = "VH-04", StopSequence = 1, Origin = AssignmentOrigin.DispatcherModified } : a).ToList()
        };
        var recalculated = _svc.Recalculate(moved, Seed.Packages, Seed.Vehicles, Seed.Timing, new[] { "VH-01", "VH-04" });
        Assert.Same(Vp(plan, "VH-02"), Vp(recalculated, "VH-02"));
        Assert.Same(Vp(plan, "VH-03"), Vp(recalculated, "VH-03"));
        Assert.Equal(6, Vp(recalculated, "VH-01").Assignments.Count);
        Assert.Single(Vp(recalculated, "VH-04").Assignments);

        var again = _svc.Recalculate(recalculated, Seed.Packages, Seed.Vehicles, Seed.Timing, Seed.Vehicles.Select(v => v.Id));
        Assert.Equal(recalculated.Alerts.Select(a => a.Id), again.Alerts.Select(a => a.Id));
        Assert.Equal(recalculated.PlanState, again.PlanState);
        Assert.Equal(recalculated.Assignments.Select(a => (a.PackageId, a.VehicleId, a.StopSequence, a.Eta)),
                     again.Assignments.Select(a => (a.PackageId, a.VehicleId, a.StopSequence, a.Eta)));
    }

    [Fact]
    public void StateMachine_Transitions()
    {
        var plan = Build(TestData.TypicalSuggestion(Seed));
        Assert.Equal(PlanState.SuggestedPlanReady, plan.PlanState);

        var modified = plan with { Assignments = plan.Assignments.Select(a => a.PackageId == "PKG-1001" ? a with { Origin = AssignmentOrigin.DispatcherModified } : a).ToList() };
        Assert.Equal(PlanState.ReadyForApproval, _svc.Recalculate(modified, Seed.Packages, Seed.Vehicles, Seed.Timing, new[] { "VH-01" }).PlanState);

        var blocked = Build(MoveAllFlexibleToVh04().Select(a => a with { Origin = AssignmentOrigin.DispatcherModified }));
        Assert.Equal(PlanState.DispatcherModified, blocked.PlanState);

        var approved = _svc.Recalculate(plan with { PlanState = PlanState.Approved }, Seed.Packages, Seed.Vehicles, Seed.Timing, Array.Empty<string>());
        Assert.Equal(PlanState.Approved, approved.PlanState);
        Assert.True(approved.IsReadOnly);
    }

    [Fact]
    public void ValidateForApproval_RejectsAlreadyApproved()
    {
        var plan = Build(TestData.TypicalSuggestion(Seed)) with { PlanState = PlanState.Approved };
        Assert.False(_svc.ValidateForApproval(plan).IsSuccess);
    }

    [Fact]
    public void ValidateForApproval_ListsEveryBlockingMessage()
    {
        var r = _svc.ValidateForApproval(Build(MoveAllFlexibleToVh04()));
        Assert.False(r.IsSuccess);
        Assert.True(r.Errors.Count >= 2);
    }

    private static List<ShipmentAssignment> MoveAllFlexibleToVh04()
    {
        var typical = TestData.TypicalSuggestion(Seed);
        var flexible = Seed.Packages.Where(p => (p.RouteId is "R1" or "R2") && p.Type != PackageType.Refrigerated).Select(p => p.Id).ToHashSet();
        var moved = typical.Where(a => flexible.Contains(a.PackageId)).OrderBy(a => a.PackageId).Select((a, i) => a with { VehicleId = "VH-04", StopSequence = i + 1 });
        return typical.Where(a => !flexible.Contains(a.PackageId)).Concat(moved).ToList();
    }
}
