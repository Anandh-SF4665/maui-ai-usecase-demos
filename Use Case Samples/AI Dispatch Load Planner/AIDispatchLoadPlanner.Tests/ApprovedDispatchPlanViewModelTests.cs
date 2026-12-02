using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.ViewModels.Approved;
using AIDispatchLoadPlanner.ViewModels.Review;

namespace AIDispatchLoadPlanner.Tests;

internal sealed class FakeManifestExporter : IManifestExporter
{
    public Result<string> ExcelResult { get; set; } = Result<string>.Success("manifest.xlsx");
    public Result<string> PrintResult { get; set; } = Result<string>.Success("manifest.pdf");
    public Exception? Throw { get; set; }
    public TaskCompletionSource? Gate { get; set; }
    public int ExcelCalls { get; private set; }
    public int PrintCalls { get; private set; }

    public async Task<Result<string>> ExportExcelAsync(CancellationToken cancellationToken = default)
    {
        ExcelCalls++;
        if (Gate is not null) await Gate.Task;
        if (Throw is not null) throw Throw;
        return ExcelResult;
    }

    public async Task<Result<string>> PrintAsync(CancellationToken cancellationToken = default)
    {
        PrintCalls++;
        if (Gate is not null) await Gate.Task;
        if (Throw is not null) throw Throw;
        return PrintResult;
    }
}

public class ApprovedDispatchPlanViewModelTests
{
    private static (ReviewFixture F, FakeManifestExporter Exporter, ApprovedDispatchPlanViewModel Vm) Create(
        bool approve = true, bool deferOne = false)
    {
        var f = new ReviewFixture();
        var exporter = new FakeManifestExporter();
        if (deferOne) Assert.True(f.Session.Defer("PKG-1001", "Customer closed until Monday").IsSuccess);
        if (approve)
        {
            Assert.True(f.Session.Approve(Guid.NewGuid()).IsSuccess);
            Assert.True(f.Navigation.NavigateTo(AppStep.ApprovedDispatchPlan).IsSuccess);
        }
        var vm = new ApprovedDispatchPlanViewModel(f.Session, f.Navigation, f.Modal, exporter, f.Base.Layout);
        return (f, exporter, vm);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(5);
        Assert.True(condition(), "Timed out waiting for the UI state.");
    }

    [Fact]
    public void BeforeApproval_ThereIsNoManifest_AndNothingCanBeExported()
    {
        var (_, _, vm) = Create(approve: false);
        Assert.False(vm.HasManifest);
        Assert.Empty(vm.Rows);
        Assert.False(vm.CanOutput);
        Assert.False(vm.ExportCommand.CanExecute(null));
        Assert.False(vm.PrintCommand.CanExecute(null));
    }

    [Fact]
    public void Manifest_ListsEveryShipment_AndEveryRowHasAType()
    {
        var (_, _, vm) = Create();
        Assert.True(vm.HasManifest);
        Assert.Equal(20, vm.Rows.Count);
        Assert.All(vm.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.TypeText)));
        Assert.Equal(
            new[] { "Standard", "Express", "Fragile", "Heavy", "Refrigerated" }.OrderBy(x => x),
            vm.Rows.Select(r => r.TypeText).Distinct().OrderBy(x => x));
        Assert.Contains(vm.Rows, r => r.Type == PackageType.Standard && r.TypeText == "Standard");
        Assert.All(vm.Rows, r => Assert.True(r.IsDispatching));
    }

    [Fact]
    public void Manifest_IsGroupedByVehicle_InStopOrder_WithReadableGroupKeys()
    {
        var (_, _, vm) = Create();
        var groups = vm.Rows.GroupBy(r => r.AssignedVehicle).ToList();
        Assert.Equal(3, groups.Count); // VH-04 has no shipments, so it has no group
        Assert.Equal("VH-01  \u00B7  Cargo Van 1  \u00B7  7 shipments  \u00B7  85% Near Capacity", groups[0].Key);
        Assert.StartsWith("VH-02", groups[1].Key);
        Assert.StartsWith("VH-03", groups[2].Key);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, groups[0].Select(r => r.StopSequence));
        Assert.Equal("PKG-1005", groups[0].First().PackageId);
    }

    [Fact]
    public void FutureDispatchShipments_FormTheirOwnGroup_AtTheEnd_WithTheirReason()
    {
        var (_, _, vm) = Create(deferOne: true);
        Assert.Equal(20, vm.Rows.Count);
        var future = vm.Rows.Single(r => r.PackageId == "PKG-1001");
        Assert.False(future.IsDispatching);
        Assert.Equal("Future Dispatch", future.Status);
        Assert.Equal("Customer closed until Monday", future.Reason);
        Assert.Equal(0, future.StopSequence);
        Assert.Null(future.EtaTime);
        Assert.Null(future.VehicleId);
        Assert.StartsWith(ManifestRow.FutureGroupPrefix, future.AssignedVehicle);
        Assert.Equal(future.AssignedVehicle, vm.Rows[^1].AssignedVehicle);
        Assert.Equal(1, vm.FutureCount);
        Assert.Equal(19, vm.DispatchingCount);
        Assert.Equal("Future Dispatch  \u00B7  Customer closed until Monday", future.StatusDetail);
    }

    [Fact]
    public void Summaries_AreCalculatedFromThePlan()
    {
        var (_, _, vm) = Create(deferOne: true);
        Assert.Equal("3 vehicles dispatching  \u00B7  19 shipments dispatching  \u00B7  1 future dispatch", vm.ExecutionSummary);
        Assert.Equal("Routes: R1 West (6)  \u00B7  R2 North (7)  \u00B7  R3 South and East (6)", vm.RouteSummary);
        Assert.StartsWith("Approved ", vm.ApprovalStamp);
        Assert.Contains("ID ", vm.ApprovalStamp);
    }

    [Fact]
    public void Rows_CarryEtaAndDeadlineTimes()
    {
        var (_, _, vm) = Create();
        var row = vm.Rows.Single(r => r.PackageId == "PKG-1005");
        Assert.Equal(new TimeSpan(8, 12, 0), row.EtaTime!.Value.TimeOfDay);
        Assert.Equal(new TimeSpan(9, 30, 0), row.DeadlineTime!.Value.TimeOfDay);
        Assert.Equal("Dispatching  \u00B7  ETA 8:12 AM", row.StatusDetail);
        Assert.Null(vm.Rows.Single(r => r.PackageId == "PKG-1001").DeadlineTime);
    }

    [Theory]
    [InlineData("express", 5)]
    [InlineData("VH-03", 6)]
    [InlineData("plano", 2)]
    [InlineData("  PKG-1010 ", 1)]
    public void Search_NarrowsTheRows_AndNeverTouchesThePlan(string term, int expected)
    {
        var (f, _, vm) = Create();
        var planBefore = f.Session.Plan;
        vm.SearchText = term;
        Assert.Equal(expected, vm.Rows.Count);
        Assert.False(vm.HasNoResults);
        Assert.Same(planBefore, f.Session.Plan);
        Assert.Equal(20, vm.TotalCount);
    }

    [Fact]
    public void Search_WithNoMatch_ShowsNoResults_AndClearRestoresEverything()
    {
        var (_, _, vm) = Create();
        vm.SearchText = "zzzz";
        Assert.Empty(vm.Rows);
        Assert.True(vm.HasNoResults);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal(20, vm.Rows.Count);
        Assert.False(vm.HasNoResults);
    }

    [Fact]
    public async Task Export_ReportsSuccess_AndLeavesTheManifestUnchanged()
    {
        var (f, exporter, vm) = Create();
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal(1, exporter.ExcelCalls);
        Assert.Equal("Exported: manifest.xlsx.", vm.Message);
        Assert.False(vm.IsMessageError);
        Assert.False(vm.IsBusy);
        Assert.Equal(20, vm.Rows.Count);
        Assert.True(f.Session.Plan!.IsReadOnly);
        vm.DismissMessageCommand.Execute(null);
        Assert.False(vm.HasMessage);
    }

    [Fact]
    public async Task Print_ReportsSuccess()
    {
        var (_, exporter, vm) = Create();
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.Equal(1, exporter.PrintCalls);
        Assert.Equal("Prepared for print: manifest.pdf.", vm.Message);
    }

    [Fact]
    public async Task ExportFailure_IsReported_AndThePageIsUnchanged()
    {
        var (f, exporter, vm) = Create();
        vm.SearchText = "express";
        exporter.ExcelResult = Result<string>.Failure("Disk is full.");
        await vm.ExportCommand.ExecuteAsync(null);

        Assert.True(vm.IsMessageError);
        Assert.Equal("Export failed. Disk is full. The manifest is unchanged.", vm.Message);
        Assert.Equal(5, vm.Rows.Count);
        Assert.Equal("express", vm.SearchText);
        Assert.True(f.Session.Plan!.IsReadOnly);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task AnExceptionFromThePlatform_IsReportedAsAFailure_NotCrashed()
    {
        var (_, exporter, vm) = Create();
        exporter.Throw = new IOException("Access denied");
        await vm.PrintCommand.ExecuteAsync(null);
        Assert.True(vm.IsMessageError);
        Assert.Contains("Print failed. Access denied", vm.Message);
        Assert.False(vm.IsBusy);
        Assert.True(vm.PrintCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhileOutputRuns_BothActionsAreDisabled_SoItCannotRunTwice()
    {
        var (_, exporter, vm) = Create();
        exporter.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = vm.ExportCommand.ExecuteAsync(null);
        await WaitFor(() => vm.IsBusy);
        Assert.False(vm.ExportCommand.CanExecute(null));
        Assert.False(vm.PrintCommand.CanExecute(null));

        exporter.Gate.SetResult();
        await running;
        Assert.False(vm.IsBusy);
        Assert.Equal(1, exporter.ExcelCalls);
    }

    [Fact]
    public async Task OpeningARow_ShowsShipmentDetails_InReadOnlyMode()
    {
        var (f, _, vm) = Create();
        var task = vm.OpenShipmentCommand.ExecuteAsync(vm.Rows.Single(r => r.PackageId == "PKG-1010"));
        await WaitFor(() => f.Modal.Current is not null);

        var details = Assert.IsType<ShipmentDetailsViewModel>(f.Modal.Current!.Content);
        Assert.Equal("PKG-1010", details.PackageId);
        Assert.False(details.ShowActions);
        Assert.Equal("Shipment Details", f.Modal.Current.Title);

        f.Modal.Close(ModalOutcome.Dismissed);
        await task;
    }

    [Fact]
    public async Task CreateNewPlan_AsksFirst_AndCancelChangesNothing()
    {
        var (f, _, vm) = Create();
        var task = vm.CreateNewPlanCommand.ExecuteAsync(null);
        await WaitFor(() => f.Modal.Current is not null);
        Assert.IsType<ConfirmationViewModel>(f.Modal.Current!.Content);
        Assert.Equal("Create New Plan", f.Modal.Current.PrimaryText);

        f.Modal.Close(ModalOutcome.Secondary);
        await task;
        Assert.True(f.Session.Plan!.IsReadOnly);
        Assert.Equal(AppStep.ApprovedDispatchPlan, f.Navigation.CurrentStep);
        Assert.Equal(20, vm.Rows.Count);
    }

    [Fact]
    public async Task CreateNewPlan_Confirmed_ResetsEverything_AndPageOneIsFreshAndUsable()
    {
        var (f, _, vm) = Create();
        f.Base.Vm.SelectedRouteIndex = 2;
        f.Base.Vm.PackageSearchText = "plano";
        f.Base.Vm.SelectedTabIndex = 1;

        var task = vm.CreateNewPlanCommand.ExecuteAsync(null);
        await WaitFor(() => f.Modal.Current is not null);
        f.Modal.Close(ModalOutcome.Primary);
        await task;

        Assert.Null(f.Session.Plan);
        Assert.Equal(AppStep.PackageIntake, f.Navigation.CurrentStep);
        Assert.False(vm.HasManifest);
        Assert.Empty(vm.Rows);
        Assert.Equal("", vm.SearchText);

        var intake = f.Base.Vm;
        Assert.Equal(0, intake.SelectedRouteIndex);
        Assert.Equal("", intake.PackageSearchText);
        Assert.Equal(0, intake.SelectedTabIndex);
        Assert.False(intake.IsInputsLocked);
        Assert.Equal(20, intake.Packages.Count);
        Assert.Equal(4, intake.Vehicles.Count);
        Assert.True(intake.CanGenerate);
        Assert.False(intake.HasError);
    }

    [Fact]
    public void LayoutFlags_FollowTheWindowWidth()
    {
        var (f, _, vm) = Create();
        f.Base.Layout.UpdateWidth(1200);
        Assert.True(vm.ShowDesktop);
        Assert.False(vm.ShowMobile);
        f.Base.Layout.UpdateWidth(500);
        Assert.False(vm.ShowDesktop);
        Assert.True(vm.ShowMobile);
    }
}
