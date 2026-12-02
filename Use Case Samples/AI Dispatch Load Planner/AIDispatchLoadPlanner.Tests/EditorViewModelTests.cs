using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.ViewModels.Intake;

namespace AIDispatchLoadPlanner.Tests;

public class PackageEditorViewModelTests
{
    [Fact]
    public void View_ShowsReadOnlyDetails_AndEligibleVehicles()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1008");
        Assert.True(vm.IsView);
        Assert.Equal("PKG-1008", vm.Title);
        Assert.Equal("Frisco, TX", vm.DestinationDisplay);
        Assert.Equal("22 lb", vm.WeightDisplay);
        Assert.Equal("R2 North", vm.RouteDisplay);
        Assert.Equal("VH-02", vm.EligibleVehiclesText);
        Assert.True(vm.ShowViewActions);
        Assert.Equal("by 10:30 AM", "by " + f.PackageEditor("PKG-1002").DeadlineDisplay);
    }

    [Fact]
    public void Edit_SavesInline_AndReturnsToView()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1001");
        vm.EditCommand.Execute(null);
        Assert.True(vm.IsEditing);
        Assert.Equal("42", vm.WeightText);

        vm.WeightText = "55.5";
        vm.Destination = "Fort Worth, TX 76102";
        vm.SaveCommand.Execute(null);

        Assert.True(vm.IsView);
        Assert.False(vm.HasErrors);
        var saved = f.Session.Session.Packages.Single(p => p.Id == "PKG-1001");
        Assert.Equal(55.5, saved.WeightLb);
        Assert.Equal("Fort Worth, TX 76102", saved.Destination);
        Assert.Equal("55.5 lb", vm.WeightDisplay);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("abc")]
    [InlineData("")]
    public void Edit_InvalidWeight_ShowsFieldError_AndKeepsSession(string weight)
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1001");
        vm.EditCommand.Execute(null);
        vm.WeightText = weight;
        vm.SaveCommand.Execute(null);

        Assert.True(vm.IsEditing);
        Assert.NotEmpty(vm.WeightError);
        Assert.True(vm.HasErrors);
        Assert.Equal(42, f.Session.Session.Packages.Single(p => p.Id == "PKG-1001").WeightLb);
    }

    [Fact]
    public void Edit_Express_NeedsAValidDeadline()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1001");
        vm.EditCommand.Execute(null);
        vm.SelectedType = PackageType.Express;
        Assert.True(vm.IsExpress);
        vm.SaveCommand.Execute(null);
        Assert.NotEmpty(vm.DeadlineError);

        vm.DeadlineText = "noon";
        vm.SaveCommand.Execute(null);
        Assert.NotEmpty(vm.DeadlineError);

        vm.DeadlineText = "11:15 AM";
        vm.SaveCommand.Execute(null);
        Assert.True(vm.IsView);
        Assert.Equal(new TimeSpan(11, 15, 0), f.Session.Session.Packages.Single(p => p.Id == "PKG-1001").ExpressDeadline);
    }

    [Fact]
    public void Edit_Cancel_RestoresOriginalValues()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1001");
        vm.EditCommand.Execute(null);
        vm.WeightText = "999";
        vm.CancelEditCommand.Execute(null);
        Assert.True(vm.IsView);
        Assert.Equal("42", vm.WeightText);
        Assert.Equal(42, f.Session.Session.Packages.Single(p => p.Id == "PKG-1001").WeightLb);
    }

    [Fact]
    public void Edit_TooHeavyForAnyVehicle_FlagsPackageOnTheIntakePage()
    {
        var f = new IntakeFixture();
        Assert.False(f.Vm.Packages.Single(p => p.Id == "PKG-1001").HasNoEligibleVehicle);
        var vm = f.PackageEditor("PKG-1001");
        vm.EditCommand.Execute(null);
        vm.WeightText = "9000";
        vm.SaveCommand.Execute(null);

        Assert.True(f.Vm.Packages.Single(p => p.Id == "PKG-1001").HasNoEligibleVehicle);
        Assert.False(f.Vm.CanGenerate);
        Assert.Equal("No eligible vehicle", vm.EligibleVehiclesText);
    }

    [Fact]
    public async Task Delete_AsksInline_ThenRemovesAndCloses()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1004");
        var shown = f.Show(vm);

        vm.RequestDeleteCommand.Execute(null);
        Assert.True(vm.IsConfirmingDelete);
        Assert.Contains("PKG-1004", vm.DeleteQuestion);
        Assert.Equal(20, f.Session.Session.Packages.Count);

        vm.ConfirmDeleteCommand.Execute(null);
        var result = await shown;
        Assert.Equal(ModalOutcome.Primary, result.Outcome);
        Assert.Equal(19, f.Session.Session.Packages.Count);
        Assert.Equal(19, f.Vm.Packages.Count);
    }

    [Fact]
    public void Delete_CanBeCancelled()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1004");
        vm.RequestDeleteCommand.Execute(null);
        vm.CancelDeleteCommand.Execute(null);
        Assert.True(vm.IsView);
        Assert.Equal(20, f.Session.Session.Packages.Count);
    }

    [Fact]
    public async Task Add_UsesNextId_AddsPackage_AndCloses()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor(null);
        var shown = f.Show(vm);
        Assert.True(vm.IsAdd);
        Assert.Equal("PKG-1021", vm.Id);
        Assert.Equal("Add package", vm.Title);

        vm.Destination = "Dallas, TX";
        vm.WeightText = "12";
        vm.VolumeText = "2";
        vm.DepthText = "20";
        vm.SelectedRoute = vm.RouteOptions.Single(r => r.Id == "R2");
        vm.SaveCommand.Execute(null);

        Assert.Equal(ModalOutcome.Primary, (await shown).Outcome);
        Assert.Equal(21, f.Session.Session.Packages.Count);
        Assert.Equal(21, f.Vm.Packages.Count);
        Assert.Equal("Dallas, TX", f.Session.Session.Packages.Last().Destination);
    }

    [Fact]
    public void Add_ValidatesEveryRequiredField()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor(null);
        vm.SelectedRoute = null;
        vm.Id = "bad";
        vm.SaveCommand.Execute(null);
        Assert.NotEmpty(vm.IdError);
        Assert.NotEmpty(vm.DestinationError);
        Assert.NotEmpty(vm.WeightError);
        Assert.NotEmpty(vm.VolumeError);
        Assert.NotEmpty(vm.DepthError);
        Assert.NotEmpty(vm.RouteError);
        Assert.Equal(20, f.Session.Session.Packages.Count);
    }

    [Fact]
    public void Add_DuplicateId_IsRejected()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor(null);
        vm.Id = "PKG-1001";
        vm.Destination = "X, TX"; vm.WeightText = "1"; vm.VolumeText = "1"; vm.DepthText = "5";
        vm.SaveCommand.Execute(null);
        Assert.Equal("This ID already exists.", vm.IdError);
        Assert.Equal(20, f.Session.Session.Packages.Count);
    }

    [Fact]
    public async Task Add_Cancel_ClosesWithoutChange()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor(null);
        var shown = f.Show(vm);
        vm.CancelEditCommand.Execute(null);
        Assert.Equal(ModalOutcome.Secondary, (await shown).Outcome);
        Assert.Equal(20, f.Session.Session.Packages.Count);
    }

    [Fact]
    public void WhenAPlanExists_EditAndDeleteAreRefused()
    {
        var f = new IntakeFixture();
        var vm = f.PackageEditor("PKG-1001");
        f.Session.ApplySuggestion(TestData.TypicalSuggestion(f.Seed));
        Assert.False(vm.ShowViewActions);
        Assert.True(vm.ShowLockedNote);

        vm.EditCommand.Execute(null);
        Assert.True(vm.IsView);
        Assert.Contains(DispatchSessionService.InputsLockedMessage, vm.Errors);
        vm.RequestDeleteCommand.Execute(null);
        Assert.True(vm.IsView);
    }
}

public class VehicleEditorViewModelTests
{
    [Fact]
    public void View_ShowsReadOnlyDetails()
    {
        var f = new IntakeFixture();
        var vm = f.VehicleEditor("VH-02");
        Assert.True(vm.IsView);
        Assert.Equal("VH-02 \u00B7 Reefer Van 2", vm.Title);
        Assert.Equal("R2 North", vm.RoutesDisplay);
        Assert.Equal("8:30 AM", vm.DepartureDisplay);
        Assert.Equal("300 lb / 55 cu ft", vm.CapacityDisplay);
        Assert.Contains("Refrigeration", vm.CapabilitiesDisplay);
        Assert.Equal("Teal", vm.ColorToken);
    }

    [Fact]
    public void Edit_ChangesDepartureAndCapabilities()
    {
        var f = new IntakeFixture();
        var vm = f.VehicleEditor("VH-01");
        vm.EditCommand.Execute(null);
        vm.DepartureText = "7:30 AM";
        vm.CapabilityChoices.Single(c => c.Capability == VehicleCapability.Refrigeration).IsSelected = true;
        vm.SaveCommand.Execute(null);

        Assert.True(vm.IsView);
        var saved = f.Session.Session.Vehicles.Single(v => v.Id == "VH-01");
        Assert.Equal(new TimeSpan(7, 30, 0), saved.DepartureTime);
        Assert.Contains(VehicleCapability.Refrigeration, saved.Capabilities);
        Assert.Equal("Blue", saved.Color);
    }

    [Fact]
    public void Edit_Validation_ShowsFieldErrors()
    {
        var f = new IntakeFixture();
        var vm = f.VehicleEditor("VH-01");
        vm.EditCommand.Execute(null);
        foreach (var r in vm.RouteChoices) r.IsSelected = false;
        vm.DepartureText = "late";
        vm.MaxWeightText = "0";
        vm.Name = " ";
        vm.SaveCommand.Execute(null);

        Assert.True(vm.IsEditing);
        Assert.NotEmpty(vm.RoutesError);
        Assert.NotEmpty(vm.DepartureError);
        Assert.NotEmpty(vm.MaxWeightError);
        Assert.NotEmpty(vm.NameError);
        Assert.Equal(320, f.Session.Session.Vehicles.Single(v => v.Id == "VH-01").MaxWeightLb);
    }

    [Fact]
    public async Task Add_UsesNextIdAndColour_AndAddsVehicle()
    {
        var f = new IntakeFixture();
        var vm = f.VehicleEditor(null);
        var shown = f.Show(vm);
        Assert.Equal("VH-05", vm.Id);
        Assert.Equal("Neutral", vm.ColorToken);
        Assert.Equal("8:00 AM", vm.DepartureText);

        vm.Name = "Spare Van";
        vm.MaxWeightText = "400";
        vm.MaxVolumeText = "80";
        vm.RouteChoices.First(r => r.Route.Id == "R3").IsSelected = true;
        vm.SaveCommand.Execute(null);

        Assert.Equal(ModalOutcome.Primary, (await shown).Outcome);
        Assert.Equal(5, f.Session.Session.Vehicles.Count);
        Assert.Equal(5, f.Vm.Vehicles.Count);
    }

    [Fact]
    public void Add_DuplicateIdAndBadFormat_AreRejected()
    {
        var f = new IntakeFixture();
        var vm = f.VehicleEditor(null);
        vm.Id = "VH-01";
        vm.SaveCommand.Execute(null);
        Assert.Equal("This ID already exists.", vm.IdError);
        vm.Id = "van5";
        vm.SaveCommand.Execute(null);
        Assert.Equal("Use the format VH-01.", vm.IdError);
        Assert.Equal(4, f.Session.Session.Vehicles.Count);
    }

    [Fact]
    public async Task Delete_ReEvaluatesPackageEligibility()
    {
        var f = new IntakeFixture();
        Assert.True(f.Vm.CanGenerate);
        var vm = f.VehicleEditor("VH-03");
        var shown = f.Show(vm);
        vm.RequestDeleteCommand.Execute(null);
        Assert.True(vm.IsConfirmingDelete);
        Assert.Equal(4, f.Session.Session.Vehicles.Count);
        vm.ConfirmDeleteCommand.Execute(null);
        await shown;

        Assert.Equal(3, f.Vm.Vehicles.Count);
        Assert.False(f.Vm.CanGenerate);
        var stuck = f.Vm.Packages.Where(p => p.HasNoEligibleVehicle).Select(p => p.Id).ToList();
        Assert.Contains("PKG-1014", stuck);
        Assert.Contains("PKG-1015", stuck);
        Assert.Contains("PKG-1018", stuck);
    }

    [Fact]
    public void WhenAPlanExists_EditIsRefused()
    {
        var f = new IntakeFixture();
        var vm = f.VehicleEditor("VH-01");
        f.Session.ApplySuggestion(TestData.TypicalSuggestion(f.Seed));
        vm.EditCommand.Execute(null);
        Assert.True(vm.IsView);
        Assert.True(vm.HasErrors);
    }
}

public class ConfigureAiViewModelTests
{
    [Fact]
    public async Task Save_RejectsInsecureEndpoint_AndStaysOpen()
    {
        var f = new IntakeFixture(configured: false);
        var vm = new ConfigureAiViewModel(f.Config, f.Modal);
        var shown = f.Show(vm);
        vm.Endpoint = "http://example.test/v1";
        vm.ApiKey = "k";
        vm.Deployment = "d";
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.True(vm.HasError);
        Assert.False(shown.IsCompleted);
        Assert.False(await f.Config.IsConfiguredAsync());
        f.Modal.Close(ModalOutcome.Dismissed);
    }

    [Fact]
    public async Task Save_StoresSettings_ClearsKeyFromForm_AndCloses()
    {
        var f = new IntakeFixture(configured: false);
        var vm = new ConfigureAiViewModel(f.Config, f.Modal);
        var shown = f.Show(vm);
        vm.Endpoint = "https://example.test/openai/v1/";
        vm.ApiKey = "super-secret";
        vm.Deployment = "gpt";
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(ModalOutcome.Primary, (await shown).Outcome);
        Assert.True(await f.Config.IsConfiguredAsync());
        Assert.Equal("", vm.ApiKey);
        Assert.DoesNotContain("super-secret", vm.ErrorMessage);
    }

    [Fact]
    public async Task Load_PrefillsEndpointButNeverTheKey_AndBlankKeyKeepsStoredKey()
    {
        var f = new IntakeFixture();
        var vm = new ConfigureAiViewModel(f.Config, f.Modal);
        await vm.LoadAsync();
        Assert.Equal("https://example.test/openai/v1", vm.Endpoint);
        Assert.Equal("", vm.ApiKey);
        Assert.True(vm.HasStoredKey);

        vm.Deployment = "new-deployment";
        var shown = f.Show(vm);
        await vm.SaveCommand.ExecuteAsync(null);
        await shown;
        Assert.Equal("test-key", (await f.Config.GetAsync())!.ApiKey);
        Assert.Equal("new-deployment", (await f.Config.GetAsync())!.Deployment);
    }
}
