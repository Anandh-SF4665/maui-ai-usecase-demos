using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Ai;
using AIDispatchLoadPlanner.ViewModels.Intake;

namespace AIDispatchLoadPlanner.Tests;

public class PackageIntakeViewModelTests
{
    [Fact]
    public void LoadsAllInputs_WithTotals_AndNoAssignments()
    {
        var f = new IntakeFixture();
        Assert.Equal(20, f.Vm.Packages.Count);
        Assert.Equal(4, f.Vm.Vehicles.Count);
        Assert.Equal("Packages (20)", f.Vm.PackagesHeader);
        Assert.Equal("Vehicles (4)", f.Vm.VehiclesHeader);
        Assert.Equal("20 packages  \u00B7  4 vehicles  \u00B7  2,004 lb  \u00B7  293 cu ft", f.Vm.TotalsText);
        Assert.Null(f.Session.Plan);
        Assert.False(f.Vm.IsInputsLocked);
        Assert.True(f.Vm.CanGenerate);
        Assert.Equal("", f.Vm.GenerateBlockMessage);
        Assert.False(f.Vm.HasNoPackages || f.Vm.HasNoPackageResults);
    }

    [Fact]
    public void RowsCarryDisplayText()
    {
        var f = new IntakeFixture();
        var express = f.Vm.Packages.Single(p => p.Id == "PKG-1002");
        Assert.Equal("18 lb", express.WeightText);
        Assert.Equal("3 cu ft", express.VolumeText);
        Assert.Equal("R1 West", express.RouteLabel);
        Assert.Equal("by 10:30 AM", express.DeadlineText);
        Assert.True(express.HasDeadline);
        var van = f.Vm.Vehicles.Single(v => v.Id == "VH-02");
        Assert.Equal("Departs 8:30 AM", van.DepartureText);
        Assert.Equal("300 lb / 55 cu ft", van.CapacityText);
        Assert.Equal("Refrigeration, Fragile handling", van.CapabilitiesText.Replace("Fragile handling, Refrigeration", "Refrigeration, Fragile handling"));
        Assert.Equal("R2 North", van.RoutesText);
    }

    [Fact]
    public void RouteFilter_AppliesToPackagesAndVehicles()
    {
        var f = new IntakeFixture();
        Assert.Equal(new[] { "All routes", "R1 West", "R2 North", "R3 South and East" }, f.Vm.RouteLabels);
        f.Vm.SelectedRouteIndex = 1;
        Assert.Equal(7, f.Vm.Packages.Count);
        Assert.Equal(new[] { "VH-01", "VH-04" }, f.Vm.Vehicles.Select(v => v.Id));
        f.Vm.SelectedRouteIndex = 3;
        Assert.Equal(6, f.Vm.Packages.Count);
        Assert.Equal(new[] { "VH-03" }, f.Vm.Vehicles.Select(v => v.Id));
        f.Vm.SelectedRouteIndex = 0;
        Assert.Equal(20, f.Vm.Packages.Count);
    }

    [Fact]
    public void TypeFilter_AndSearch_Combine()
    {
        var f = new IntakeFixture();
        f.Vm.SelectedTypeIndex = f.Vm.TypeLabels.ToList().IndexOf("Express");
        Assert.Equal(5, f.Vm.Packages.Count);
        f.Vm.SelectedRouteIndex = 2; // R2
        Assert.Equal(new[] { "PKG-1010", "PKG-1019" }, f.Vm.Packages.Select(p => p.Id));
        f.Vm.SelectedTypeIndex = 0;
        f.Vm.SelectedRouteIndex = 0;
        f.Vm.PackageSearchText = "plano";
        Assert.Equal(new[] { "PKG-1007", "PKG-1012" }, f.Vm.Packages.Select(p => p.Id));
        f.Vm.PackageSearchText = "PKG-1015";
        Assert.Single(f.Vm.Packages);
    }

    [Fact]
    public void VehicleSearch_MatchesIdOrName()
    {
        var f = new IntakeFixture();
        f.Vm.VehicleSearchText = "reefer";
        Assert.Equal(new[] { "VH-02" }, f.Vm.Vehicles.Select(v => v.Id));
        f.Vm.VehicleSearchText = "vh-03";
        Assert.Equal(new[] { "VH-03" }, f.Vm.Vehicles.Select(v => v.Id));
    }

    [Fact]
    public void NoResults_IsDistinctFromNoData_AndClearFiltersRestores()
    {
        var f = new IntakeFixture();
        f.Vm.PackageSearchText = "zzz";
        Assert.Empty(f.Vm.Packages);
        Assert.True(f.Vm.HasNoPackageResults);
        Assert.False(f.Vm.HasNoPackages);
        f.Vm.ClearFiltersCommand.Execute(null);
        Assert.Equal(20, f.Vm.Packages.Count);
        Assert.False(f.Vm.HasNoPackageResults);
    }

    [Fact]
    public void EmptyData_ShowsNoData_AndBlocksGenerate()
    {
        var f = new IntakeFixture();
        foreach (var id in f.Session.Session.Packages.Select(p => p.Id).ToList()) f.Session.RemovePackage(id);
        Assert.True(f.Vm.HasNoPackages);
        Assert.False(f.Vm.HasNoPackageResults);
        Assert.False(f.Vm.CanGenerate);
        Assert.Contains("Add at least one package", f.Vm.GenerateBlockMessage);
        Assert.Equal("0 packages  \u00B7  4 vehicles  \u00B7  0 lb  \u00B7  0 cu ft", f.Vm.TotalsText);
    }

    [Fact]
    public void NoAvailableVehicle_BlocksGenerate()
    {
        var f = new IntakeFixture();
        foreach (var id in f.Session.Session.Vehicles.Select(v => v.Id).ToList()) f.Session.RemoveVehicle(id);
        Assert.True(f.Vm.HasNoVehicles);
        Assert.Contains("available vehicle", f.Vm.GenerateBlockMessage);
        Assert.False(f.Vm.GenerateCommand.CanExecute(null));
    }

    [Fact]
    public void PackageWithNoEligibleVehicle_IsFlagged_AndBlocksGeneration()
    {
        var f = new IntakeFixture();
        f.Session.RemoveVehicle("VH-02");
        var flagged = f.Vm.Packages.Where(p => p.HasNoEligibleVehicle).Select(p => p.Id).ToList();
        Assert.Contains("PKG-1008", flagged);
        Assert.Contains("PKG-1009", flagged);
        Assert.Equal("No eligible vehicle", f.Vm.Packages.First(p => p.Id == "PKG-1008").NoEligibleText);
        Assert.False(f.Vm.CanGenerate);
        Assert.False(f.Vm.GenerateCommand.CanExecute(null));
        Assert.Contains("PKG-1008", f.Vm.GenerateBlockMessage);
        Assert.Contains("have no eligible vehicle", f.Vm.GenerateBlockMessage);
    }

    [Fact]
    public async Task Generate_Blocked_NeverCallsTheService()
    {
        var f = new IntakeFixture();
        f.Session.RemoveVehicle("VH-02");
        f.Vm.GenerateCommand.Execute(null);
        await Task.Delay(20);
        Assert.Empty(f.Fake.Calls);
        Assert.Null(f.Session.Plan);
    }

    [Fact]
    public void Tabs_SwitchState()
    {
        var f = new IntakeFixture();
        Assert.True(f.Vm.IsPackagesTab);
        f.Vm.SelectedTabIndex = 1;
        Assert.True(f.Vm.IsVehiclesTab);
        Assert.False(f.Vm.IsPackagesTab);
        Assert.Equal(IntakeTab.Vehicles, f.Vm.ActiveTab);
    }

    // ----- Generate -----

    [Fact]
    public async Task Generate_Success_CreatesValidatedPlan_AndOpensReview()
    {
        var f = new IntakeFixture();
        f.Fake.Enqueue(f.ValidResponse());
        await f.Vm.GenerateCommand.ExecuteAsync(null);

        Assert.NotNull(f.Session.Plan);
        Assert.Equal(AppStep.DispatchPlanReview, f.Navigation.CurrentStep);
        Assert.False(f.Vm.HasError);
        Assert.False(f.Vm.IsGenerating);
        Assert.True(f.Vm.IsInputsLocked);
        Assert.False(f.Vm.AddPackageCommand.CanExecute(null));
        Assert.False(f.Vm.AddVehicleCommand.CanExecute(null));
    }

    [Fact]
    public async Task Generate_SendsOnlyEligibleVehiclesPerPackage()
    {
        var f = new IntakeFixture();
        f.Fake.Enqueue(f.ValidResponse());
        await f.Vm.GenerateCommand.ExecuteAsync(null);
        using var doc = System.Text.Json.JsonDocument.Parse(f.Fake.Calls.Single().User);
        var pkg = doc.RootElement.GetProperty("packages").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "PKG-1008");
        Assert.Equal(new[] { "VH-02" }, pkg.GetProperty("allowedVehicleIds").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task Generate_MissingCredentials_ShowsStateWithoutCallingService()
    {
        var f = new IntakeFixture(configured: false);
        await f.Vm.LoadAsync();
        Assert.False(f.Vm.IsAiConfigured);
        Assert.True(f.Vm.ShowAiBanner);

        await f.Vm.GenerateCommand.ExecuteAsync(null);
        Assert.Equal(AiFailureKind.MissingCredentials, f.Vm.ErrorKind);
        Assert.True(f.Vm.ShowConfigure);
        Assert.False(f.Vm.ShowRetry);
        Assert.Empty(f.Fake.Calls);
        Assert.Null(f.Session.Plan);
        Assert.Equal(20, f.Vm.Packages.Count);
        Assert.Equal(AppStep.PackageIntake, f.Navigation.CurrentStep);
    }

    [Theory]
    [InlineData(AiFailureKind.NetworkError)]
    [InlineData(AiFailureKind.Timeout)]
    [InlineData(AiFailureKind.HttpError)]
    public async Task Generate_ServiceFailure_PreservesDataAndOffersRetry(AiFailureKind kind)
    {
        var f = new IntakeFixture();
        f.Fake.Enqueue(AiResult<string>.Fail(kind, "boom", kind == AiFailureKind.HttpError ? 503 : null));
        await f.Vm.GenerateCommand.ExecuteAsync(null);

        Assert.Equal(kind, f.Vm.ErrorKind);
        Assert.True(f.Vm.ShowRetry);
        Assert.False(f.Vm.ShowConfigure);
        Assert.NotEmpty(f.Vm.ErrorTitle);
        Assert.Null(f.Session.Plan);
        Assert.Equal(20, f.Vm.Packages.Count);
        Assert.Equal(4, f.Vm.Vehicles.Count);
        Assert.Equal(AppStep.PackageIntake, f.Navigation.CurrentStep);
        Assert.False(f.Vm.IsGenerating);
        Assert.True(f.Vm.RetryCommand.CanExecute(null));
    }

    [Fact]
    public async Task Generate_HttpError_ShowsStatus()
    {
        var f = new IntakeFixture();
        f.Fake.Enqueue(AiResult<string>.Fail(AiFailureKind.HttpError, "x", 503));
        await f.Vm.GenerateCommand.ExecuteAsync(null);
        Assert.Contains("503", f.Vm.ErrorTitle);
    }

    [Fact]
    public async Task Generate_InvalidResponse_IsRejected_NoFabricatedPlan()
    {
        var f = new IntakeFixture();
        f.Fake.Enqueue("{ this is not json");
        await f.Vm.GenerateCommand.ExecuteAsync(null);

        Assert.Equal(AiFailureKind.InvalidResponse, f.Vm.ErrorKind);
        Assert.Contains("rejected", f.Vm.ErrorTitle);
        Assert.NotEmpty(f.Vm.ErrorDetail);
        Assert.True(f.Vm.ShowRetry);
        Assert.Null(f.Session.Plan);
        Assert.Equal(AppStep.PackageIntake, f.Navigation.CurrentStep);
    }

    [Fact]
    public async Task Generate_ResponseWithIneligibleVehicle_IsRejected()
    {
        var f = new IntakeFixture();
        var items = AiTestData.Typical(f.Seed).Select(i => i.Pkg == "PKG-1008" ? (i.Pkg, "VH-01", i.Seq) : i).ToList();
        f.Fake.Enqueue(AiTestData.ResponseJson(items));
        await f.Vm.GenerateCommand.ExecuteAsync(null);
        Assert.Equal(AiFailureKind.InvalidResponse, f.Vm.ErrorKind);
        Assert.Null(f.Session.Plan);
    }

    [Fact]
    public async Task Retry_AfterFailure_SucceedsAndClearsError()
    {
        var f = new IntakeFixture();
        f.Fake.Enqueue(AiResult<string>.Fail(AiFailureKind.NetworkError, "down"));
        f.Fake.Enqueue(f.ValidResponse());
        await f.Vm.GenerateCommand.ExecuteAsync(null);
        Assert.True(f.Vm.HasError);

        await f.Vm.RetryCommand.ExecuteAsync(null);
        Assert.False(f.Vm.HasError);
        Assert.Equal(AppStep.DispatchPlanReview, f.Navigation.CurrentStep);
        Assert.Equal(2, f.Fake.Calls.Count);
    }

    [Fact]
    public async Task DismissError_ClearsState()
    {
        var f = new IntakeFixture();
        f.Fake.Enqueue(AiResult<string>.Fail(AiFailureKind.Timeout, "slow"));
        await f.Vm.GenerateCommand.ExecuteAsync(null);
        f.Vm.DismissErrorCommand.Execute(null);
        Assert.False(f.Vm.HasError);
        Assert.Equal("", f.Vm.ErrorTitle);
    }

    [Fact]
    public async Task WhileGenerating_StateIsBusy_AndGenerateIsDisabled_ThenCancelStaysQuiet()
    {
        var gated = new GatedChatClient();
        var f = new IntakeFixture(gated);
        var run = f.Vm.GenerateCommand.ExecuteAsync(null);
        await gated.Started.Task;

        Assert.True(f.Vm.IsGenerating);
        Assert.False(f.Vm.CanGenerate);
        Assert.False(f.Vm.GenerateCommand.CanExecute(null));

        f.Vm.CancelGenerateCommand.Execute(null);
        await run;
        Assert.False(f.Vm.IsGenerating);
        Assert.False(f.Vm.HasError);
        Assert.Null(f.Session.Plan);
        Assert.True(f.Vm.CanGenerate);
    }

    // ----- Supporting screens from the page -----

    [Fact]
    public async Task OpenPackage_ShowsDetailsModal()
    {
        var f = new IntakeFixture();
        f.Layout.UpdateWidth(1200);
        var open = f.Vm.OpenPackageCommand.ExecuteAsync(f.Vm.Packages[0]);
        Assert.Equal(ModalPresentation.Dialog, f.Modal.Presentation);
        Assert.Equal("Package details", f.Modal.Current!.Title);
        Assert.IsType<PackageEditorViewModel>(f.Modal.Current.Content);
        f.Modal.Close(ModalOutcome.Dismissed);
        await open;
    }

    [Fact]
    public async Task OnMobileWidth_TheSameContentOpensAsABottomSheet()
    {
        var f = new IntakeFixture();
        f.Layout.UpdateWidth(400);
        var open = f.Vm.AddVehicleCommand.ExecuteAsync(null);
        Assert.Equal(ModalPresentation.BottomSheet, f.Modal.Presentation);
        Assert.IsType<VehicleEditorViewModel>(f.Modal.Current!.Content);
        f.Modal.Close(ModalOutcome.Dismissed);
        await open;
    }

    [Fact]
    public async Task ConfigureAi_SavesAndClearsMissingCredentials()
    {
        var f = new IntakeFixture(configured: false);
        await f.Vm.GenerateCommand.ExecuteAsync(null);
        Assert.True(f.Vm.ShowConfigure);

        var open = f.Vm.ConfigureAiCommand.ExecuteAsync(null);
        var dialog = Assert.IsType<ConfigureAiViewModel>(f.Modal.Current!.Content);
        dialog.Endpoint = "https://example.test/openai/v1";
        dialog.ApiKey = "secret";
        dialog.Deployment = "gpt";
        await dialog.SaveCommand.ExecuteAsync(null);
        await open;

        Assert.True(f.Vm.IsAiConfigured);
        Assert.False(f.Vm.HasError);
        Assert.Equal("", dialog.ApiKey);
    }

    [Fact]
    public async Task CredentialsArrivingLater_ClearTheBanner_WithoutReopeningThePage()
    {
        var f = new IntakeFixture(configured: false);
        await f.Vm.LoadAsync();
        Assert.False(f.Vm.IsAiConfigured);

        Assert.True((await f.Config.SaveAsync("https://example.test/openai/v1", "key", "dep")).IsSuccess);
        for (var i = 0; i < 50 && !f.Vm.IsAiConfigured; i++) await Task.Delay(10);

        Assert.True(f.Vm.IsAiConfigured);
    }
}
