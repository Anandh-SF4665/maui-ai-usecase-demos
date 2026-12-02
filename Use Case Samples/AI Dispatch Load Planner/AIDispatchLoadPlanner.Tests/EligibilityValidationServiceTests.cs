using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

public class EligibilityValidationServiceTests
{
    private static readonly SeedData Seed = TestData.Seed();
    private readonly EligibilityValidationService _svc = new();

    private IEnumerable<string> Eligible(string packageId) =>
        _svc.GetEligibleVehicles(Seed.Packages.Single(p => p.Id == packageId), Seed.Vehicles).Select(v => v.Id);

    [Theory]
    [InlineData("PKG-1008")]
    [InlineData("PKG-1009")]
    public void Refrigerated_OnlyVH02(string id) => Assert.Equal(new[] { "VH-02" }, Eligible(id));

    [Theory]
    [InlineData("PKG-1014")]
    [InlineData("PKG-1015")]
    [InlineData("PKG-1018")]
    public void Heavy_OnlyVH03(string id) => Assert.Equal(new[] { "VH-03" }, Eligible(id));

    [Fact]
    public void R1Standard_VH01AndVH04_NeverVH02()
    {
        var ids = Eligible("PKG-1001").ToList();
        Assert.Equal(new[] { "VH-01", "VH-04" }, ids);
        Assert.DoesNotContain("VH-02", ids);
    }

    [Fact]
    public void R2Fragile_VH02AndVH04()
        => Assert.Equal(new[] { "VH-02", "VH-04" }, Eligible("PKG-1011"));

    [Fact]
    public void R3Standard_OnlyVH03()
        => Assert.Equal(new[] { "VH-03" }, Eligible("PKG-1013"));

    [Fact]
    public void WrongRoute_ReportsRouteReason()
    {
        var r = _svc.Check(TestData.Package(route: "R1"), TestData.Vehicle(route: "R2"));
        Assert.False(r.IsEligible);
        Assert.Contains(IneligibilityReason.RouteNotServed, r.Reasons);
        Assert.NotEmpty(r.Messages);
    }

    [Fact]
    public void MissingCapability_ReportsCapabilityReason()
    {
        var r = _svc.Check(TestData.Package(type: PackageType.Fragile), TestData.Vehicle());
        Assert.Contains(IneligibilityReason.MissingCapability, r.Reasons);
        Assert.True(_svc.IsEligible(TestData.Package(type: PackageType.Fragile), TestData.Vehicle(caps: VehicleCapability.FragileHandling)));
    }

    [Theory]
    [InlineData(VehicleStatus.InService)]
    [InlineData(VehicleStatus.Unavailable)]
    public void UnavailableVehicle_IsIneligible(VehicleStatus status)
    {
        var r = _svc.Check(TestData.Package(), TestData.Vehicle() with { Status = status });
        Assert.Contains(IneligibilityReason.VehicleNotAvailable, r.Reasons);
    }

    [Fact]
    public void Oversize_ByWeightOrVolume_IsIneligible()
    {
        Assert.Contains(IneligibilityReason.ExceedsVehicleMaximum, _svc.Check(TestData.Package(lb: 101), TestData.Vehicle()).Reasons);
        Assert.Contains(IneligibilityReason.ExceedsVehicleMaximum, _svc.Check(TestData.Package(cuFt: 101), TestData.Vehicle()).Reasons);
        Assert.True(_svc.IsEligible(TestData.Package(lb: 100, cuFt: 100), TestData.Vehicle()));
    }

    [Fact]
    public void EligibilityIgnoresCurrentLoad()
    {
        // A vehicle that is already full is still eligible; capacity is an alert, not an eligibility reason.
        Assert.True(_svc.IsEligible(TestData.Package(lb: 99), TestData.Vehicle()));
    }
}
