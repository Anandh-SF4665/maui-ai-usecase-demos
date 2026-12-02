using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Ai;
using AIDispatchLoadPlanner.ViewModels.Review;

namespace AIDispatchLoadPlanner.Tests;

/// <summary>A session that already holds the typical suggested plan, with a Review ViewModel on top.</summary>
internal sealed class ReviewFixture
{
    public IntakeFixture Base { get; }
    public DispatchSessionService Session => Base.Session;
    public ModalService Modal => Base.Modal;
    public NavigationService Navigation => Base.Navigation;
    public FakeChatCompletionClient Fake => Base.Fake;
    public DispatchPlanReviewViewModel Vm { get; }

    public ReviewFixture(bool configured = true, bool withConsiderations = false)
    {
        Base = new IntakeFixture(configured: configured);
        var suggestion = TestData.TypicalSuggestion(Base.Seed)
            .Select(a => withConsiderations ? a with { ConsiderationText = "Route match and capacity fit." } : a).ToList();
        Assert.True(Session.ApplySuggestion(suggestion).IsSuccess);
        Assert.True(Navigation.NavigateTo(AppStep.DispatchPlanReview).IsSuccess);
        Vm = new DispatchPlanReviewViewModel(Session, Navigation, new DispatchPlanningService(Base.Client),
            Base.Config, TestData.Validation(), Modal, Base.Layout);
    }

    public VehiclePanelViewModel Panel(string vehicleId) => Vm.Panels.Single(p => p.VehicleId == vehicleId);
    public ShipmentRowViewModel Row(string packageId) => Vm.Panels.SelectMany(p => p.Shipments).Single(r => r.PackageId == packageId);

    public IReadOnlyList<ShipmentAssignment> Assignments => Session.Plan!.Assignments;
    public ShipmentAssignment Assignment(string packageId) => Assignments.Single(a => a.PackageId == packageId);

    /// <summary>Typical plan with a few shipments moved, re-sequenced per vehicle, as a model response.</summary>
    public string AlternativeJson(params (string Pkg, string Veh)[] moves)
    {
        var map = AiTestData.Typical(Base.Seed).ToDictionary(x => x.Pkg, x => x.Veh);
        foreach (var (pkg, veh) in moves) map[pkg] = veh;
        var depth = Base.Seed.Packages.ToDictionary(p => p.Id, p => p.DepthMinutes);
        var items = map.GroupBy(kv => kv.Value)
            .SelectMany(g => g.OrderBy(kv => depth[kv.Key]).Select((kv, i) => (kv.Key, g.Key, i + 1)));
        return AiTestData.ResponseJson(items);
    }

    /// <summary>Starts a command that opens a modal and returns once the modal is showing content of the given type.</summary>
    public static async Task<T> WaitForModal<T>(ModalService modal) where T : class
    {
        for (var i = 0; i < 200; i++)
        {
            if (modal.Current?.Content is T found) return found;
            await Task.Delay(5);
        }
        throw new Xunit.Sdk.XunitException($"Modal of type {typeof(T).Name} did not open.");
    }
}
