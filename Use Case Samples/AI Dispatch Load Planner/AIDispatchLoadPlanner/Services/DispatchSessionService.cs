using AIDispatchLoadPlanner.Models;

namespace AIDispatchLoadPlanner.Services;

/// <summary>
/// In-memory workflow state for one planning session. Applies dispatcher changes (reassign, reorder,
/// defer), protects them from regeneration, gates approval and resets to the seed data.
/// </summary>
public sealed class DispatchSessionService
{
    private readonly PlanValidationService _validation;
    private readonly EligibilityValidationService _eligibility;
    private readonly TimeProvider _time;
    private SeedData? _seed;

    public DispatchSessionService(PlanValidationService validation, EligibilityValidationService eligibility, TimeProvider? time = null)
    {
        _validation = validation;
        _eligibility = eligibility;
        _time = time ?? TimeProvider.System;
    }

    public DispatchSession Session { get; private set; } = new();
    public DispatchPlan? Plan => Session.Plan;
    public event EventHandler? Changed;

    public void Initialize(SeedData seed)
    {
        _seed = seed;
        Session = CreateSession(seed);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Discards the plan, pinned changes, filters and any edits, restoring the seed data.</summary>
    public void Reset()
    {
        Session = _seed is null ? new DispatchSession() : CreateSession(_seed);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Builds a plan from validated AI suggestions. Pinned dispatcher changes always win over the suggestion.
    /// </summary>
    public Result<DispatchPlan> ApplySuggestion(IEnumerable<ShipmentAssignment> suggested)
    {
        if (Plan?.IsReadOnly == true) return Result<DispatchPlan>.Failure("The approved plan is read-only.");

        var merged = suggested
            .Where(a => !Session.Pinned.ContainsKey(a.PackageId))
            .Select(a => a with { Origin = AssignmentOrigin.AiSuggested })
            .Concat(Session.Pinned.Values)
            .ToList();

        var plan = _validation.BuildPlan(Session.Packages, Session.Vehicles, merged, Session.Timing, _time.GetUtcNow());
        Session.Plan = plan;
        Session.LastAiError = null;
        SyncPinned();
        Changed?.Invoke(this, EventArgs.Empty);
        return Result<DispatchPlan>.Success(Session.Plan);
    }

    public Result Reassign(string packageId, string vehicleId)
    {
        var guard = Guard(packageId, out var package);
        if (!guard.IsSuccess) return guard;
        var vehicle = Session.Vehicles.FirstOrDefault(v => v.Id == vehicleId);
        if (vehicle is null) return Result.Failure($"Vehicle {vehicleId} does not exist.");

        var check = _eligibility.Check(package!, vehicle);
        if (!check.IsEligible) return Result.Failure(check.Messages);

        var current = Plan!.Assignments.First(a => a.PackageId == packageId);
        if (current.Status == AssignmentStatus.Assigned && current.VehicleId == vehicleId) return Result.Success();

        var nextSequence = Plan.Assignments.Where(a => a.VehicleId == vehicleId).Select(a => a.StopSequence).DefaultIfEmpty(0).Max() + 1;
        var changed = current with
        {
            VehicleId = vehicleId,
            StopSequence = nextSequence,
            Status = AssignmentStatus.Assigned,
            Origin = AssignmentOrigin.DispatcherModified,
            FutureDispatchReason = null
        };
        return Commit(packageId, changed, new[] { vehicleId, current.VehicleId });
    }

    /// <summary>Moves a stop to a 1-based position within its vehicle's route.</summary>
    public Result MoveStop(string packageId, int newSequence)
    {
        var guard = Guard(packageId, out _);
        if (!guard.IsSuccess) return guard;

        var current = Plan!.Assignments.First(a => a.PackageId == packageId);
        if (current.Status != AssignmentStatus.Assigned || current.VehicleId is null)
            return Result.Failure($"{packageId} is not on a vehicle route.");

        var route = Plan.Assignments.Where(a => a.VehicleId == current.VehicleId).OrderBy(a => a.StopSequence).ToList();
        if (newSequence < 1 || newSequence > route.Count)
            return Result.Failure($"Stop position must be between 1 and {route.Count}.");

        route.RemoveAll(a => a.PackageId == packageId);
        route.Insert(newSequence - 1, current);

        var changedAssignments = route
            .Select((a, i) => a with { StopSequence = i + 1, Origin = AssignmentOrigin.DispatcherModified })
            .ToList();
        var others = Plan.Assignments.Where(a => a.VehicleId != current.VehicleId).Concat(changedAssignments);
        return Apply(others, new[] { current.VehicleId });
    }

    public Result Defer(string packageId, string? reason)
    {
        var guard = Guard(packageId, out _);
        if (!guard.IsSuccess) return guard;
        if (string.IsNullOrWhiteSpace(reason)) return Result.Failure("A reason is required to schedule a shipment for future dispatch.");

        var current = Plan!.Assignments.First(a => a.PackageId == packageId);
        var changed = current with
        {
            VehicleId = null,
            StopSequence = 0,
            Status = AssignmentStatus.FutureDispatch,
            Origin = AssignmentOrigin.DispatcherModified,
            FutureDispatchReason = reason.Trim()
        };
        return Commit(packageId, changed, new[] { current.VehicleId });
    }

    /// <summary>
    /// Approves the plan after final validation. A repeat call with the same id is a no-op success;
    /// a different id on an approved plan is rejected.
    /// </summary>
    public Result Approve(Guid approvalId)
    {
        if (Plan is null) return Result.Failure("There is no plan to approve.");
        if (Plan.PlanState == PlanState.Approved)
            return Plan.ApprovalId == approvalId ? Result.Success() : Result.Failure("This plan is already approved.");

        var validation = _validation.ValidateForApproval(Plan);
        if (!validation.IsSuccess) return validation;

        Session.Plan = Plan with { PlanState = PlanState.Approved, ApprovalId = approvalId, ApprovedAt = _time.GetUtcNow() };
        Changed?.Invoke(this, EventArgs.Empty);
        return Result.Success();
    }

    private Result Guard(string packageId, out Package? package)
    {
        package = Session.Packages.FirstOrDefault(p => p.Id == packageId);
        if (Plan is null) return Result.Failure("There is no plan yet.");
        if (Plan.IsReadOnly) return Result.Failure("The approved plan is read-only.");
        if (package is null) return Result.Failure($"Package {packageId} does not exist.");
        return Result.Success();
    }

    private Result Commit(string packageId, ShipmentAssignment changed, IEnumerable<string?> affectedVehicles)
    {
        var assignments = Plan!.Assignments.Select(a => a.PackageId == packageId ? changed : a);
        return Apply(assignments, affectedVehicles);
    }

    private Result Apply(IEnumerable<ShipmentAssignment> assignments, IEnumerable<string?> affectedVehicles)
    {
        var affected = affectedVehicles.Where(v => v is not null).Select(v => v!).ToList();
        var updated = Plan! with { Assignments = assignments.ToList() };
        Session.Plan = _validation.Recalculate(updated, Session.Packages, Session.Vehicles, Session.Timing, affected);
        SyncPinned();
        Changed?.Invoke(this, EventArgs.Empty);
        return Result.Success();
    }

    private void SyncPinned()
    {
        foreach (var a in Session.Plan!.Assignments.Where(a => a.IsPinned))
            Session.Pinned[a.PackageId] = a;
    }

    private static DispatchSession CreateSession(SeedData seed) => new()
    {
        Packages = seed.Packages.ToList(),
        Vehicles = seed.Vehicles.ToList(),
        Routes = seed.Routes.ToList(),
        Timing = seed.Timing
    };
}
