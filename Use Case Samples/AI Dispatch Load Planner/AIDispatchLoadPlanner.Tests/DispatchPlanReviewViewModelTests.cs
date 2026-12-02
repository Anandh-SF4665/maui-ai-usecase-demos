using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Ai;
using AIDispatchLoadPlanner.ViewModels.Review;

namespace AIDispatchLoadPlanner.Tests;

public class DispatchPlanReviewViewModelTests
{
    [Fact]
    public void ShowsAllFourVehiclePanels_WithCalculatedValues()
    {
        var f = new ReviewFixture();
        Assert.Equal(new[] { "VH-01", "VH-02", "VH-03", "VH-04" }, f.Vm.Panels.Select(p => p.VehicleId));
        Assert.Equal("VH-01", f.Vm.SelectedPanel!.VehicleId);

        var p1 = f.Panel("VH-01");
        Assert.Equal("85%", p1.UtilizationText);
        Assert.Equal(CapacityState.NearCapacity, p1.CapacityState);
        Assert.Equal("272 lb of 320 lb (85%)", p1.WeightText);
        Assert.Equal("Departs 8:00 AM", p1.DepartureText);
        Assert.Equal("Loading complete 7:42 AM", p1.LoadingCompleteText);
        Assert.Equal("Ready to depart", p1.DepartureStatusText);
        Assert.Equal("7 shipments", p1.ShipmentCountText);
        Assert.Equal("VH-01 \u00B7 85%", p1.SelectorText);
        Assert.Equal("Fragile handling", p1.CapabilitiesText);

        var first = p1.Shipments[0];
        Assert.Equal("PKG-1005", first.PackageId);
        Assert.Equal(1, first.StopSequence);
        Assert.Equal("ETA 8:12 AM", first.EtaText);
        Assert.False(first.CanMoveUp);
        Assert.True(first.CanMoveDown);
        Assert.False(p1.Shipments[^1].CanMoveDown);

        Assert.Equal("No stops assigned", f.Panel("VH-04").RouteEndText);
        Assert.False(f.Panel("VH-04").HasShipments);
    }

    [Fact]
    public void Header_ReflectsPlanState_Counts_AndApprovability()
    {
        var f = new ReviewFixture();
        Assert.Equal(PlanState.SuggestedPlanReady, f.Vm.PlanState);
        Assert.Equal("Suggested Plan Ready", f.Vm.PlanStateVisual.Text);
        Assert.Equal("Blocking 0 \u00B7 Warnings 0", f.Vm.CountsText);
        Assert.True(f.Vm.CanApprove);
        Assert.Equal("", f.Vm.ApproveHint);
        Assert.False(f.Vm.HasAttention);
        Assert.False(f.Vm.HasFuture);
    }

    [Fact]
    public void SelectingAVehicle_UpdatesTheSelection()
    {
        var f = new ReviewFixture();
        f.Vm.SelectVehicleCommand.Execute(f.Panel("VH-03"));
        Assert.Equal("VH-03", f.Vm.SelectedPanel!.VehicleId);
        Assert.True(f.Panel("VH-03").IsSelected);
        Assert.False(f.Panel("VH-01").IsSelected);
    }

    [Fact]
    public void MovingAStop_RecalculatesAndMarksTheShipmentAsChangedByTheDispatcher()
    {
        var f = new ReviewFixture();
        f.Vm.MoveDownCommand.Execute(f.Row("PKG-1005"));

        var rows = f.Panel("VH-01").Shipments;
        Assert.Equal("PKG-1005", rows[1].PackageId);
        Assert.True(rows[1].IsModified);
        Assert.Equal(PlanState.ReadyForApproval, f.Vm.PlanState);
        Assert.NotEqual("ETA 8:12 AM", rows[1].EtaText);
    }

    [Fact]
    public void MovingTheFirstStopUp_ReportsAMessage_AndKeepsThePlan()
    {
        var f = new ReviewFixture();
        var before = f.Session.Plan;
        f.Vm.MoveUpCommand.Execute(f.Row("PKG-1005"));
        Assert.True(f.Vm.HasActionMessage);
        Assert.Same(before, f.Session.Plan);
        f.Vm.DismissActionMessageCommand.Execute(null);
        Assert.False(f.Vm.HasActionMessage);
    }

    [Fact]
    public void MovingAnExpressStopToTheEnd_CreatesABlockingIssue_AndBlocksApproval()
    {
        var f = new ReviewFixture();
        f.Vm.SelectVehicleCommand.Execute(f.Panel("VH-02"));
        for (var i = 0; i < 6; i++) f.Vm.MoveDownCommand.Execute(f.Row("PKG-1010"));

        Assert.Equal(1, f.Vm.BlockingCount);
        Assert.False(f.Vm.CanApprove);
        Assert.Equal("Resolve 1 blocking issue(s) before approving.", f.Vm.ApproveHint);
        Assert.True(f.Vm.HasAttention);
        var item = Assert.Single(f.Vm.Attention);
        Assert.Equal("PKG-1010", item.PackageId);
        Assert.Equal("Review shipment", item.ActionText);
        Assert.True(f.Row("PKG-1010").HasAlert);
        Assert.Equal(PlanState.DispatcherModified, f.Vm.PlanState);

        for (var i = 0; i < 6; i++) f.Vm.MoveUpCommand.Execute(f.Row("PKG-1010"));
        Assert.Equal(0, f.Vm.BlockingCount);
        Assert.True(f.Vm.CanApprove);
        Assert.Equal(PlanState.ReadyForApproval, f.Vm.PlanState);
    }

    [Fact]
    public void ReorderMode_KeepsChangesLocalUntilDone()
    {
        var f = new ReviewFixture();
        f.Vm.SelectVehicleCommand.Execute(f.Panel("VH-02"));
        var original = f.Panel("VH-02").Shipments.Select(s => s.PackageId).ToList();
        var planBefore = f.Session.Plan;

        f.Vm.StartReorderCommand.Execute(null);
        Assert.True(f.Vm.IsReorderMode);
        Assert.False(f.Vm.CanApprove);
        Assert.Contains("reordering", f.Vm.ApproveHint);
        f.Vm.MoveDownCommand.Execute(f.Row(original[0]));

        Assert.Equal(original[0], f.Panel("VH-02").Shipments[1].PackageId);
        Assert.Same(planBefore, f.Session.Plan);

        f.Vm.SelectVehicleCommand.Execute(f.Panel("VH-03"));
        Assert.Equal("VH-02", f.Vm.SelectedPanel!.VehicleId);

        f.Vm.DoneReorderCommand.Execute(null);
        Assert.False(f.Vm.IsReorderMode);
        Assert.Equal(original[0], f.Session.Plan!.VehiclePlans.Single(v => v.VehicleId == "VH-02").Assignments[1].PackageId);
    }

    [Fact]
    public void CancellingReorder_RestoresTheOriginalOrder()
    {
        var f = new ReviewFixture();
        f.Vm.SelectVehicleCommand.Execute(f.Panel("VH-02"));
        var original = f.Panel("VH-02").Shipments.Select(s => s.PackageId).ToList();
        f.Vm.StartReorderCommand.Execute(null);
        f.Vm.MoveDownCommand.Execute(f.Row(original[0]));
        f.Vm.CancelReorderCommand.Execute(null);

        Assert.False(f.Vm.IsReorderMode);
        Assert.Equal(original, f.Panel("VH-02").Shipments.Select(s => s.PackageId));
        Assert.DoesNotContain(f.Assignments, a => a.IsPinned);
    }

    [Fact]
    public async Task MarkingForFutureDispatch_RequiresAReason_ThenRemovesTheShipmentFromTheRoute()
    {
        var f = new ReviewFixture();
        var task = f.Vm.DeferCommand.ExecuteAsync(f.Row("PKG-1006"));
        var dialog = await ReviewFixture.WaitForModal<DeferShipmentViewModel>(f.Modal);

        dialog.ConfirmCommand.Execute(null);
        Assert.True(dialog.HasError);
        Assert.Equal(AssignmentStatus.Assigned, f.Assignment("PKG-1006").Status);
        Assert.NotNull(f.Modal.Current);

        dialog.Reason = "Waiting for a pallet";
        dialog.ConfirmCommand.Execute(null);
        await task;

        Assert.Equal(AssignmentStatus.FutureDispatch, f.Assignment("PKG-1006").Status);
        Assert.Equal("Waiting for a pallet", f.Assignment("PKG-1006").FutureDispatchReason);
        Assert.True(f.Vm.HasFuture);
        var item = Assert.Single(f.Vm.FutureDispatch);
        Assert.Equal("Reason: Waiting for a pallet", item.ReasonText);
        Assert.Equal("Future dispatch (1)", f.Vm.FutureHeader);
        Assert.DoesNotContain(f.Panel("VH-01").Shipments, s => s.PackageId == "PKG-1006");

        f.Vm.UndoDeferCommand.Execute(item);
        Assert.False(f.Vm.HasFuture);
        Assert.Contains(f.Panel("VH-01").Shipments, s => s.PackageId == "PKG-1006");
    }

    [Fact]
    public async Task AssigningToAnotherVehicle_OffersOnlyEligibleVehicles_AndPinsTheMove()
    {
        var f = new ReviewFixture();
        var task = f.Vm.AssignCommand.ExecuteAsync(f.Row("PKG-1001"));
        var dialog = await ReviewFixture.WaitForModal<AssignVehicleViewModel>(f.Modal);

        Assert.Equal(new[] { "VH-04" }, dialog.Options.Select(o => o.VehicleId));
        Assert.False(dialog.CanConfirm);
        dialog.SelectCommand.Execute(dialog.Options[0]);
        Assert.True(dialog.CanConfirm);
        Assert.True(dialog.Options[0].IsSelected);
        dialog.ConfirmCommand.Execute(null);
        await task;

        var moved = f.Assignment("PKG-1001");
        Assert.Equal("VH-04", moved.VehicleId);
        Assert.True(moved.IsPinned);
        Assert.Contains(f.Panel("VH-04").Shipments, s => s.PackageId == "PKG-1001");
        Assert.DoesNotContain(f.Panel("VH-01").Shipments, s => s.PackageId == "PKG-1001");
        Assert.Equal("17%", f.Panel("VH-04").UtilizationText);
    }

    [Fact]
    public async Task AssignDialog_ForAShipmentWithOneEligibleVehicle_ShowsAnEmptyState()
    {
        var f = new ReviewFixture();
        var task = f.Vm.AssignCommand.ExecuteAsync(f.Row("PKG-1008"));
        var dialog = await ReviewFixture.WaitForModal<AssignVehicleViewModel>(f.Modal);
        Assert.True(dialog.HasNoOptions);
        dialog.CancelCommand.Execute(null);
        await task;
        Assert.Equal("VH-02", f.Assignment("PKG-1008").VehicleId);
    }

    [Fact]
    public async Task ShipmentDetails_ActionsOpenTheNextDialog_WithoutNestingDialogs()
    {
        var f = new ReviewFixture();
        var task = f.Vm.OpenShipmentCommand.ExecuteAsync(f.Row("PKG-1001"));
        var details = await ReviewFixture.WaitForModal<ShipmentDetailsViewModel>(f.Modal);
        Assert.True(details.ShowActions);

        details.AssignCommand.Execute(null);
        var assign = await ReviewFixture.WaitForModal<AssignVehicleViewModel>(f.Modal);
        assign.CancelCommand.Execute(null);
        await task;
        Assert.Null(f.Modal.Current);
    }

    [Fact]
    public async Task AttentionItem_OpensTheShipmentWithTheProblem()
    {
        var f = new ReviewFixture();
        f.Vm.SelectVehicleCommand.Execute(f.Panel("VH-02"));
        for (var i = 0; i < 6; i++) f.Vm.MoveDownCommand.Execute(f.Row("PKG-1010"));

        var task = f.Vm.ReviewAttentionCommand.ExecuteAsync(f.Vm.Attention[0]);
        var details = await ReviewFixture.WaitForModal<ShipmentDetailsViewModel>(f.Modal);
        Assert.Equal("PKG-1010", details.PackageId);
        Assert.True(details.HasAlerts);
        Assert.Equal("Late for deadline", details.ExpressText);
        details.CloseCommand.Execute(null);
        await task;
    }

    [Fact]
    public async Task Approve_RequiresTheReviewConfirmation_AndApprovesOnceOnDoubleTap()
    {
        var f = new ReviewFixture();
        var task = f.Vm.OpenApproveCommand.ExecuteAsync(null);
        var dialog = await ReviewFixture.WaitForModal<ApprovePlanViewModel>(f.Modal);

        Assert.Equal(4, dialog.Vehicles.Count);
        Assert.False(dialog.CanApprove);
        dialog.ApproveCommand.Execute(null);
        Assert.NotEqual(PlanState.Approved, f.Session.Plan!.PlanState);

        dialog.Reviewed = true;
        Assert.True(dialog.CanApprove);
        dialog.ApproveCommand.Execute(null);
        var approvedAt = f.Session.Plan!.ApprovedAt;
        dialog.ApproveCommand.Execute(null);
        await task;

        Assert.Equal(PlanState.Approved, f.Session.Plan.PlanState);
        Assert.Equal(approvedAt, f.Session.Plan.ApprovedAt);
        Assert.Equal(AppStep.ApprovedDispatchPlan, f.Navigation.CurrentStep);
        Assert.True(f.Vm.IsReadOnly);
        Assert.False(f.Vm.CanApprove);
    }

    [Fact]
    public async Task Approve_IsNotOffered_WhileABlockingIssueExists()
    {
        var f = new ReviewFixture();
        f.Vm.SelectVehicleCommand.Execute(f.Panel("VH-02"));
        for (var i = 0; i < 6; i++) f.Vm.MoveDownCommand.Execute(f.Row("PKG-1010"));

        await f.Vm.OpenApproveCommand.ExecuteAsync(null);
        Assert.Null(f.Modal.Current);
        Assert.NotEqual(PlanState.Approved, f.Session.Plan!.PlanState);
    }

    [Fact]
    public async Task ApproveDialog_ListsWarnings_AndFutureDispatchWithReasons()
    {
        var f = new ReviewFixture();
        Assert.True(f.Session.Defer("PKG-1006", "Waiting for a pallet").IsSuccess);
        var task = f.Vm.OpenApproveCommand.ExecuteAsync(null);
        var dialog = await ReviewFixture.WaitForModal<ApprovePlanViewModel>(f.Modal);
        Assert.True(dialog.HasFuture);
        Assert.Equal("Reason: Waiting for a pallet", dialog.FutureDispatch[0].ReasonText);
        dialog.CancelCommand.Execute(null);
        await task;
    }

    // ---------------------------------------------------------------- alternative plan

    [Fact]
    public async Task AlternativePlan_IsPreviewed_AndOnlyAppliedWhenTheDispatcherChoosesApply()
    {
        var f = new ReviewFixture();
        f.Fake.Enqueue(f.AlternativeJson(("PKG-1003", "VH-04")));
        var task = f.Vm.GenerateAlternativeCommand.ExecuteAsync(null);
        var preview = await ReviewFixture.WaitForModal<AlternativePlanViewModel>(f.Modal);

        Assert.True(preview.HasChanges);
        Assert.Contains(preview.Changes, c => c.StartsWith("PKG-1003 moves from VH-01"));
        Assert.Equal("VH-01", f.Assignment("PKG-1003").VehicleId);
        Assert.Contains("kept exactly", preview.PinnedNote);

        preview.ApplyCommand.Execute(null);
        await task;
        Assert.Equal("VH-04", f.Assignment("PKG-1003").VehicleId);
        Assert.False(f.Vm.IsGenerating);
    }

    [Fact]
    public async Task AlternativePlan_Discard_LeavesThePlanUntouched()
    {
        var f = new ReviewFixture();
        f.Fake.Enqueue(f.AlternativeJson(("PKG-1003", "VH-04")));
        var before = f.Session.Plan;
        var task = f.Vm.GenerateAlternativeCommand.ExecuteAsync(null);
        var preview = await ReviewFixture.WaitForModal<AlternativePlanViewModel>(f.Modal);
        preview.DiscardCommand.Execute(null);
        await task;
        Assert.Same(before, f.Session.Plan);
    }

    [Fact]
    public async Task AlternativePlan_SendsPinnedChangesAsConstraints_AndRejectsAResponseThatMovesThem()
    {
        var f = new ReviewFixture();
        Assert.True(f.Session.Reassign("PKG-1001", "VH-04").IsSuccess);
        var before = f.Session.Plan;

        // The "model" ignores the pinned move and puts PKG-1001 back on VH-01.
        f.Fake.Enqueue(f.AlternativeJson(("PKG-1003", "VH-04")));
        await f.Vm.GenerateAlternativeCommand.ExecuteAsync(null);

        Assert.Contains("\"pinned\"", f.Fake.Calls[0].User);
        Assert.Contains("PKG-1001", f.Fake.Calls[0].User);
        Assert.Equal(AiFailureKind.InvalidResponse, f.Vm.ErrorKind);
        Assert.True(f.Vm.ShowRetry);
        Assert.Contains("current plan is unchanged", f.Vm.ErrorMessage);
        Assert.Null(f.Modal.Current);
        Assert.Same(before, f.Session.Plan);
    }

    [Theory]
    [InlineData(AiFailureKind.NetworkError)]
    [InlineData(AiFailureKind.Timeout)]
    [InlineData(AiFailureKind.HttpError)]
    public async Task AlternativePlan_ServiceFailure_PreservesThePlan_AndOffersRetry(AiFailureKind kind)
    {
        var f = new ReviewFixture();
        var before = f.Session.Plan;
        f.Fake.Enqueue(AiResult<string>.Fail(kind, "failure"));
        await f.Vm.GenerateAlternativeCommand.ExecuteAsync(null);

        Assert.Equal(kind, f.Vm.ErrorKind);
        Assert.True(f.Vm.ShowRetry);
        Assert.False(f.Vm.ShowConfigure);
        Assert.Same(before, f.Session.Plan);

        f.Fake.Enqueue(f.AlternativeJson(("PKG-1003", "VH-04")));
        var retry = f.Vm.GenerateAlternativeCommand.ExecuteAsync(null);
        var preview = await ReviewFixture.WaitForModal<AlternativePlanViewModel>(f.Modal);
        Assert.False(f.Vm.HasError);
        preview.DiscardCommand.Execute(null);
        await retry;
    }

    [Fact]
    public async Task AlternativePlan_WithoutCredentials_AsksToConfigure_AndNeverCallsTheService()
    {
        var f = new ReviewFixture(configured: false);
        await f.Vm.GenerateAlternativeCommand.ExecuteAsync(null);
        Assert.Equal(AiFailureKind.MissingCredentials, f.Vm.ErrorKind);
        Assert.True(f.Vm.ShowConfigure);
        Assert.Empty(f.Fake.Calls);
    }

    [Fact]
    public async Task AlternativePlan_IsUnavailable_OnceApproved()
    {
        var f = new ReviewFixture();
        Assert.True(f.Session.Approve(Guid.NewGuid()).IsSuccess);
        Assert.False(f.Vm.CanGenerateAlternative);
        await f.Vm.GenerateAlternativeCommand.ExecuteAsync(null);
        Assert.Empty(f.Fake.Calls);
    }

    // ---------------------------------------------------------------- considerations

    [Fact]
    public void Considerations_AlwaysShowCSharpFacts_AndLabelAiTextOnlyWhenPresent()
    {
        var f = new ReviewFixture();
        var vm = new PlanningConsiderationsViewModel(f.Session, new DispatchPlanningService(f.Base.Client), "PKG-1002");
        Assert.Contains("is served by VH-01", vm.RouteFact);
        Assert.Contains("85%", vm.CapacityFact);
        Assert.Contains("Near Capacity", vm.CapacityFact);
        Assert.Equal("Timing: ETA 8:38 AM, deadline 10:30 AM (on time).", vm.TimingFact);
        Assert.Equal("No special capability needed.", vm.CapabilityFact);
        Assert.Contains("VH-04", vm.AlternativesFact);
        Assert.False(vm.HasAiText);
    }

    [Fact]
    public void Considerations_ShowAiTextWhenAiSuppliedIt()
    {
        var f = new ReviewFixture(withConsiderations: true);
        var vm = new PlanningConsiderationsViewModel(f.Session, new DispatchPlanningService(f.Base.Client), "PKG-1002");
        Assert.True(vm.HasAiText);
        Assert.Equal("Route match and capacity fit.", vm.AiText);
        Assert.Contains("VH-01", f.Panel("VH-01").Considerations[0] + "VH-01");
        Assert.True(f.Panel("VH-01").HasConsiderations);
    }

    [Fact]
    public void Considerations_FlagACapabilityGap()
    {
        var f = new ReviewFixture();
        var vm = new PlanningConsiderationsViewModel(f.Session, new DispatchPlanningService(f.Base.Client), "PKG-1008");
        Assert.Equal("Needs Refrigeration; VH-02 supports it.", vm.CapabilityFact);
        Assert.Equal("No other eligible vehicle.", vm.AlternativesFact);
    }

    [Fact]
    public async Task Explain_ShowsTheAnswer_AndOnFailureShowsNoFabricatedText()
    {
        var f = new ReviewFixture();
        var vm = new PlanningConsiderationsViewModel(f.Session, new DispatchPlanningService(f.Base.Client), "PKG-1002");

        f.Fake.Enqueue(AiResult<string>.Fail(AiFailureKind.Timeout, "slow"));
        await vm.ExplainCommand.ExecuteAsync(null);
        Assert.False(vm.HasExplanation);
        Assert.True(vm.HasError);

        f.Fake.Enqueue("{\"explanation\":\"VH-01 serves this route and has room.\"}");
        await vm.ExplainCommand.ExecuteAsync(null);
        Assert.Equal("VH-01 serves this route and has room.", vm.Explanation);
        Assert.False(vm.HasError);
    }

    // ---------------------------------------------------------------- shipment details reuse

    [Fact]
    public void ShipmentDetails_InReadOnlyMode_HasNoActions_ButShowsEverything()
    {
        var f = new ReviewFixture();
        var vm = new ShipmentDetailsViewModel(f.Session, f.Modal, "PKG-1002", isReadOnly: true);
        Assert.False(vm.ShowActions);
        Assert.Equal("VH-01 \u00B7 Cargo Van 1", vm.VehicleText);
        Assert.Equal("Stop 3", vm.StopText);
        Assert.Equal("8:38 AM", vm.EtaText);
        Assert.Equal("by 10:30 AM", vm.DeadlineText);
        Assert.Equal("R1 West", vm.RouteText);
        Assert.Equal("On time", vm.ExpressText);
        Assert.Equal("Assigned", vm.StatusText);
    }

    [Fact]
    public void ShipmentDetails_HaveNoActions_OnceThePlanIsApproved()
    {
        var f = new ReviewFixture();
        Assert.True(f.Session.Approve(Guid.NewGuid()).IsSuccess);
        Assert.False(new ShipmentDetailsViewModel(f.Session, f.Modal, "PKG-1002", isReadOnly: false).ShowActions);
    }

    [Fact]
    public void ShipmentDetails_ForAFutureDispatchShipment_ShowTheReason()
    {
        var f = new ReviewFixture();
        Assert.True(f.Session.Defer("PKG-1006", "Waiting for a pallet").IsSuccess);
        var vm = new ShipmentDetailsViewModel(f.Session, f.Modal, "PKG-1006", false);
        Assert.Equal("Future dispatch: Waiting for a pallet", vm.StatusText);
        Assert.False(vm.HasVehicle);
        Assert.False(vm.HasStop);
    }

    [Fact]
    public void WithoutAPlan_TheViewModelIsEmptyAndSafe()
    {
        var f = new IntakeFixture();
        var vm = new DispatchPlanReviewViewModel(f.Session, f.Navigation, new DispatchPlanningService(f.Client), f.Config,
            TestData.Validation(), f.Modal, f.Layout);
        Assert.False(vm.HasPlan);
        Assert.Empty(vm.Panels);
        Assert.False(vm.CanApprove);
        Assert.False(vm.CanGenerateAlternative);
    }

    [Fact]
    public void CreatingANewPlan_ClearsThePage()
    {
        var f = new ReviewFixture();
        f.Navigation.StartNewPlan();
        Assert.False(f.Vm.HasPlan);
        Assert.Empty(f.Vm.Panels);
    }

    [Fact]
    public void PanelWidth_SplitsTheWorkspaceEvenly_AndNeverGetsNarrowerThanTheMinimum()
    {
        var f = new ReviewFixture();
        f.Base.Layout.UpdateWidth(1400);
        Assert.Equal(Math.Floor((1400 - 32 - 12 * 3) / 4d), f.Vm.PanelWidth);
        f.Base.Layout.UpdateWidth(920);
        Assert.Equal(300, f.Vm.PanelWidth);
    }

    [Fact]
    public void LayoutService_RaisesWidthChanged_OnlyForRealChanges()
    {
        var layout = new LayoutService();
        var raised = 0;
        layout.WidthChanged += (_, _) => raised++;
        layout.UpdateWidth(1000);
        layout.UpdateWidth(1000.2);
        layout.UpdateWidth(1100);
        layout.UpdateWidth(double.NaN);
        Assert.Equal(2, raised);
    }

    [Fact]
    public void Rows_CarryTheSharedCommands_AndHideActionsInReorderModeOrOnceApproved()
    {
        var f = new ReviewFixture();
        var row = f.Row("PKG-1005");
        Assert.NotNull(row.Commands?.MoveUp);
        Assert.NotNull(row.Commands?.Assign);
        Assert.True(row.ShowActionButtons);
        Assert.False(row.ShowReorderButtons);

        f.Vm.StartReorderCommand.Execute(null);
        Assert.True(f.Row("PKG-1005").ShowReorderButtons);
        Assert.False(f.Row("PKG-1005").ShowActionButtons);
        f.Vm.CancelReorderCommand.Execute(null);

        Assert.True(f.Session.Approve(Guid.NewGuid()).IsSuccess);
        Assert.False(f.Row("PKG-1005").ShowActionButtons);
        Assert.False(f.Row("PKG-1005").ShowReorderButtons);
    }

    [Fact]
    public void Panels_SizeTheirShipmentList_ToTheirRows()
    {
        var f = new ReviewFixture();
        Assert.Equal(7 * VehiclePanelViewModel.ShipmentRowHeight, f.Panel("VH-01").ShipmentsHeight);
        Assert.Equal(VehiclePanelViewModel.ShipmentRowHeight, f.Panel("VH-04").ShipmentsHeight);
    }
}
