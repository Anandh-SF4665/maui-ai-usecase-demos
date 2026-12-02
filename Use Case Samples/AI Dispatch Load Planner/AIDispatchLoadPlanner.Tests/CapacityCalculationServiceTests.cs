using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

public class CapacityCalculationServiceTests
{
    private readonly CapacityCalculationService _svc = new();

    [Theory]
    [InlineData(0, CapacityState.Normal)]
    [InlineData(79.9, CapacityState.Normal)]
    [InlineData(80, CapacityState.NearCapacity)]
    [InlineData(90, CapacityState.NearCapacity)]
    [InlineData(90.1, CapacityState.Review)]
    [InlineData(100, CapacityState.Review)]
    [InlineData(100.1, CapacityState.Blocked)]
    [InlineData(250, CapacityState.Blocked)]
    public void GetState_Boundaries(double percent, CapacityState expected)
        => Assert.Equal(expected, _svc.GetState(percent));

    [Fact]
    public void Calculate_UsesLargerOfWeightAndVolume()
    {
        var vehicle = TestData.Vehicle(lb: 100, cuFt: 50);
        var r = _svc.Calculate(new[] { TestData.Package(lb: 30, cuFt: 45) }, vehicle);
        Assert.Equal(30, r.WeightPercent);
        Assert.Equal(90, r.VolumePercent);
        Assert.Equal(90, r.UtilizationPercent);
        Assert.Equal(CapacityState.NearCapacity, r.State);
    }

    [Fact]
    public void Calculate_ExactlyFull_IsReviewNotBlocked()
    {
        var r = _svc.Calculate(new[] { TestData.Package(lb: 100, cuFt: 10) }, TestData.Vehicle());
        Assert.Equal(CapacityState.Review, r.State);
    }

    [Fact]
    public void Calculate_Empty_IsNormalZero()
    {
        var r = _svc.Calculate(Array.Empty<Package>(), TestData.Vehicle());
        Assert.Equal(0, r.UtilizationPercent);
        Assert.Equal(CapacityState.Normal, r.State);
    }

    [Fact]
    public void Calculate_SeedRoutes_MatchSpecScenarios()
    {
        var seed = TestData.Seed();
        CapacityResult For(string route, string vehicle) =>
            _svc.Calculate(seed.Packages.Where(p => p.RouteId == route), seed.Vehicles.Single(v => v.Id == vehicle));
        var r1 = For("R1", "VH-01");
        Assert.Equal(272, r1.UsedWeightLb);
        Assert.Equal(CapacityState.NearCapacity, r1.State);
        Assert.Equal(CapacityState.Normal, For("R2", "VH-02").State);
        Assert.Equal(CapacityState.NearCapacity, For("R3", "VH-03").State);
    }

    [Fact]
    public void PlanExcludesFutureDispatchFromCapacity()
    {
        var session = TestData.NewSession();
        session.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed()));
        var before = session.Plan!.VehiclePlans.Single(v => v.VehicleId == "VH-01").UtilizationPercent;
        Assert.True(session.Defer("PKG-1006", "Customer closed").IsSuccess);
        var after = session.Plan!.VehiclePlans.Single(v => v.VehicleId == "VH-01").UtilizationPercent;
        Assert.True(after < before);
        Assert.Equal((272 - 85) * 100.0 / 320, session.Plan.VehiclePlans.Single(v => v.VehicleId == "VH-01").WeightPercent, 6);
    }
}
