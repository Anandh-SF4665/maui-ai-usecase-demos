using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Presentation;

namespace AIDispatchLoadPlanner.Tests;

public class NavigationServiceTests
{
    private static (NavigationService Nav, DispatchSessionService Session) Create()
    {
        var session = TestData.NewSession();
        return (new NavigationService(session), session);
    }

    private static void GivePlan(DispatchSessionService session) =>
        Assert.True(session.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed())).IsSuccess);

    [Fact]
    public void StartsOnIntake_AndGatesLaterPagesWithoutAPlan()
    {
        var (nav, _) = Create();
        Assert.Equal(AppStep.PackageIntake, nav.CurrentStep);
        Assert.False(nav.CanNavigateTo(AppStep.DispatchPlanReview));
        Assert.False(nav.CanNavigateTo(AppStep.ApprovedDispatchPlan));
        var result = nav.NavigateTo(AppStep.DispatchPlanReview);
        Assert.False(result.IsSuccess);
        Assert.Equal(AppStep.PackageIntake, nav.CurrentStep);
    }

    [Fact]
    public void ValidatedPlan_OpensReview_ButNotTheManifest()
    {
        var (nav, session) = Create();
        GivePlan(session);
        Assert.True(nav.NavigateTo(AppStep.DispatchPlanReview).IsSuccess);
        Assert.Equal(AppStep.DispatchPlanReview, nav.CurrentStep);
        Assert.False(nav.CanNavigateTo(AppStep.ApprovedDispatchPlan));
        Assert.True(nav.CanNavigateTo(AppStep.PackageIntake));
    }

    [Fact]
    public void Approval_OpensManifest_AndLocksEarlierPages()
    {
        var (nav, session) = Create();
        GivePlan(session);
        nav.NavigateTo(AppStep.DispatchPlanReview);
        Assert.True(session.Approve(Guid.NewGuid()).IsSuccess);

        Assert.Equal(AppStep.DispatchPlanReview, nav.CurrentStep);
        Assert.True(nav.NavigateTo(AppStep.ApprovedDispatchPlan).IsSuccess);
        Assert.False(nav.CanNavigateTo(AppStep.DispatchPlanReview));
        Assert.False(nav.CanNavigateTo(AppStep.PackageIntake));
    }

    [Fact]
    public void StartNewPlan_ResetsTheSession_AndReturnsToIntake()
    {
        var (nav, session) = Create();
        GivePlan(session);
        session.Approve(Guid.NewGuid());
        nav.NavigateTo(AppStep.ApprovedDispatchPlan);

        nav.StartNewPlan();

        Assert.Equal(AppStep.PackageIntake, nav.CurrentStep);
        Assert.Null(session.Plan);
        Assert.False(nav.CanNavigateTo(AppStep.ApprovedDispatchPlan));
    }

    [Fact]
    public void ExternalSessionReset_ReturnsToIntake()
    {
        var (nav, session) = Create();
        GivePlan(session);
        nav.NavigateTo(AppStep.DispatchPlanReview);
        session.Reset();
        Assert.Equal(AppStep.PackageIntake, nav.CurrentStep);
    }

    [Fact]
    public void StepChanged_FiresOnlyOnRealChanges()
    {
        var (nav, session) = Create();
        GivePlan(session);
        var raised = new List<AppStep>();
        nav.StepChanged += (_, s) => raised.Add(s);
        nav.NavigateTo(AppStep.PackageIntake);
        nav.NavigateTo(AppStep.DispatchPlanReview);
        nav.NavigateTo(AppStep.DispatchPlanReview);
        Assert.Equal(new[] { AppStep.DispatchPlanReview }, raised);
    }
}

public class LayoutServiceTests
{
    [Theory]
    [InlineData(899.9, false)]
    [InlineData(900, true)]
    [InlineData(1400, true)]
    [InlineData(360, false)]
    public void Breakpoint_Is900(double width, bool desktop)
    {
        var layout = new LayoutService();
        layout.UpdateWidth(width);
        Assert.Equal(desktop, layout.IsDesktopLayout);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidWidths_AreIgnored(double width)
    {
        var layout = new LayoutService();
        layout.UpdateWidth(1000);
        layout.UpdateWidth(width);
        Assert.Equal(1000, layout.Width);
        Assert.True(layout.IsDesktopLayout);
    }

    [Fact]
    public void LayoutChanged_FiresOnlyWhenTheLayoutFlips()
    {
        var layout = new LayoutService();
        var count = 0;
        layout.LayoutChanged += (_, _) => count++;
        layout.UpdateWidth(1000);
        layout.UpdateWidth(1200);
        layout.UpdateWidth(500);
        layout.UpdateWidth(400);
        Assert.Equal(2, count);
    }
}

public class ModalServiceTests
{
    private static ModalRequest Request(object? content = null) =>
        new() { Title = "Shipment Details", Content = content ?? new object(), PrimaryText = "Save", SecondaryText = "Cancel" };

    [Fact]
    public void SameContent_IsDialogOnDesktop_AndBottomSheetOnMobile()
    {
        var layout = new LayoutService();
        var modal = new ModalService(layout);
        var content = new object();
        Assert.Equal(ModalPresentation.None, modal.Presentation);

        layout.UpdateWidth(1280);
        _ = modal.ShowAsync(Request(content));
        Assert.Equal(ModalPresentation.Dialog, modal.Presentation);

        layout.UpdateWidth(400);
        Assert.Equal(ModalPresentation.BottomSheet, modal.Presentation);
        Assert.Same(content, modal.Current!.Content);
    }

    [Fact]
    public async Task Close_CompletesWithOutcomeAndValue()
    {
        var modal = new ModalService(new LayoutService());
        var task = modal.ShowAsync(Request());
        modal.Close(ModalOutcome.Primary, 42);
        var result = await task;
        Assert.Equal(ModalOutcome.Primary, result.Outcome);
        Assert.Equal(42, result.Value);
        Assert.Null(modal.Current);
        Assert.Equal(ModalPresentation.None, modal.Presentation);
    }

    [Fact]
    public async Task ShowingASecondModal_DismissesTheFirst()
    {
        var modal = new ModalService(new LayoutService());
        var first = modal.ShowAsync(Request());
        _ = modal.ShowAsync(Request());
        Assert.Equal(ModalOutcome.Dismissed, (await first).Outcome);
        Assert.NotNull(modal.Current);
    }

    [Fact]
    public void Close_WithNothingOpen_IsANoOp()
    {
        var modal = new ModalService(new LayoutService());
        var raised = 0;
        modal.Changed += (_, _) => raised++;
        modal.Close(ModalOutcome.Dismissed);
        Assert.Equal(0, raised);
    }

    [Fact]
    public void Changed_FiresOnShowCloseAndLayoutFlip()
    {
        var layout = new LayoutService();
        var modal = new ModalService(layout);
        var raised = 0;
        modal.Changed += (_, _) => raised++;
        _ = modal.ShowAsync(Request());
        layout.UpdateWidth(1200);
        modal.Close(ModalOutcome.Secondary);
        Assert.Equal(3, raised);
    }
}

public class StatePresentationTests
{
    private static void AssertComplete(StateVisual v)
    {
        Assert.False(string.IsNullOrWhiteSpace(v.Text));
        Assert.False(string.IsNullOrWhiteSpace(v.Icon));
        Assert.False(string.IsNullOrWhiteSpace(v.ColorKey));
        Assert.Equal(v.ColorKey + "Container", v.BackgroundKey);
        Assert.False(string.IsNullOrWhiteSpace(v.AccessibleName));
    }

    [Fact]
    public void EveryCapacityState_HasTextIconAndColour() =>
        Enum.GetValues<CapacityState>().ToList().ForEach(s => AssertComplete(StatePresentation.ForCapacity(s)));

    [Fact]
    public void EveryAlertSeverity_HasTextIconAndColour() =>
        Enum.GetValues<AlertSeverity>().ToList().ForEach(s => AssertComplete(StatePresentation.ForSeverity(s)));

    [Fact]
    public void EveryPackageType_HasABadge_IncludingStandard() =>
        Enum.GetValues<PackageType>().ToList().ForEach(t => AssertComplete(StatePresentation.ForPackageType(t)));

    [Fact]
    public void EveryPlanState_HasTextIconAndColour() =>
        Enum.GetValues<PlanState>().ToList().ForEach(s => AssertComplete(StatePresentation.ForPlanState(s)));

    [Fact]
    public void ExpressTiming_HasVisualsForEveryDeadlineState()
    {
        AssertComplete(StatePresentation.ForExpressTiming(ExpressTiming.OnTime));
        AssertComplete(StatePresentation.ForExpressTiming(ExpressTiming.AtRisk));
        AssertComplete(StatePresentation.ForExpressTiming(ExpressTiming.Late));
    }

    [Fact]
    public void CapacityText_MatchesTheSpec()
    {
        Assert.Equal("Normal", StatePresentation.ForCapacity(CapacityState.Normal).Text);
        Assert.Equal("Near Capacity", StatePresentation.ForCapacity(CapacityState.NearCapacity).Text);
        Assert.Equal("Review", StatePresentation.ForCapacity(CapacityState.Review).Text);
        Assert.Equal("Over Capacity", StatePresentation.ForCapacity(CapacityState.Blocked).Text);
    }

    [Fact]
    public void CapacityStates_UseDistinctIconsAndColours()
    {
        var visuals = Enum.GetValues<CapacityState>().Select(StatePresentation.ForCapacity).ToList();
        Assert.Equal(4, visuals.Select(v => v.Icon).Distinct().Count());
        Assert.Equal(4, visuals.Select(v => v.ColorKey).Distinct().Count());
    }

    [Fact]
    public void PackageTypes_UseDistinctIcons() =>
        Assert.Equal(5, Enum.GetValues<PackageType>().Select(t => StatePresentation.ForPackageType(t).Icon).Distinct().Count());

    [Fact]
    public void AiSuggestionLabel_IsSparkle() =>
        Assert.Equal("AI suggestion", StatePresentation.AiSuggestion.Text);

    [Theory]
    [InlineData("Blue", "VehicleBlue")]
    [InlineData("Teal", "VehicleTeal")]
    [InlineData("Orange", "VehicleOrange")]
    [InlineData("Purple", "VehiclePurple")]
    [InlineData("Pink", "VehicleNeutral")]
    [InlineData(null, "VehicleNeutral")]
    public void VehicleColorKey_MapsSeedColours(string? token, string expected) =>
        Assert.Equal(expected, StatePresentation.VehicleColorKey(token));

    [Fact]
    public void SeedVehicleColours_AllMapToANamedVehicleKey() =>
        Assert.DoesNotContain(TestData.Seed().Vehicles, v => StatePresentation.VehicleColorKey(v.Color) == "VehicleNeutral");
}
