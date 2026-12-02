using System.Text;
using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

public class DispatchDataServiceTests
{
    private static readonly SeedData Seed = TestData.Seed();

    [Fact]
    public void Seed_HasExpectedCounts()
    {
        Assert.Equal(3, Seed.Routes.Count);
        Assert.Equal(4, Seed.Vehicles.Count);
        Assert.Equal(20, Seed.Packages.Count);
        Assert.Equal(2004, Seed.Packages.Sum(p => p.WeightLb));
        Assert.Equal(293, Seed.Packages.Sum(p => p.VolumeCuFt));
    }

    [Fact]
    public void Seed_HasExpectedTypeAndRouteCounts()
    {
        var types = Seed.Packages.GroupBy(p => p.Type).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(7, types[PackageType.Standard]);
        Assert.Equal(5, types[PackageType.Express]);
        Assert.Equal(3, types[PackageType.Fragile]);
        Assert.Equal(3, types[PackageType.Heavy]);
        Assert.Equal(2, types[PackageType.Refrigerated]);
        var routes = Seed.Packages.GroupBy(p => p.RouteId).ToDictionary(g => g.Key, g => (g.Count(), g.Sum(p => p.WeightLb), g.Sum(p => p.VolumeCuFt)));
        Assert.Equal((7, 272d, 43d), routes["R1"]);
        Assert.Equal((7, 226d, 37d), routes["R2"]);
        Assert.Equal((6, 1506d, 213d), routes["R3"]);
    }

    [Fact]
    public void Seed_EveryPackageHasAnEligibleVehicle()
    {
        var eligibility = new EligibilityValidationService();
        foreach (var p in Seed.Packages)
            Assert.NotEmpty(eligibility.GetEligibleVehicles(p, Seed.Vehicles));
    }

    [Fact]
    public void Seed_TimingConstantsAndTimes()
    {
        Assert.Equal(new TimeSpan(7, 15, 0), Seed.Timing.DockStart);
        Assert.Equal(8, Seed.Timing.ServiceMinutes);
        Assert.Equal(new TimeSpan(17, 0, 0), Seed.Timing.ShiftEnd);
        Assert.Equal(15, Seed.Timing.LoadMinutesFor(PackageType.Heavy));
        Assert.Equal(new TimeSpan(7, 45, 0), Seed.Vehicles.Single(v => v.Id == "VH-04").DepartureTime);
        Assert.Equal(new TimeSpan(10, 0, 0), Seed.Packages.Single(p => p.Id == "PKG-1010").ExpressDeadline);
    }

    [Fact]
    public void Load_InvalidJson_Fails()
    {
        var r = new DispatchDataService().Load(new MemoryStream(Encoding.UTF8.GetBytes("{ nope")));
        Assert.False(r.IsSuccess);
    }

    [Fact]
    public void Load_DuplicateIdsAndExpressWithoutDeadline_AreReported()
    {
        const string json = """
        { "routes":[{"id":"R1","name":"West"}],
          "vehicles":[{"id":"VH-01","name":"A","routeIds":["R1"],"departure":"8:00 AM","maxWeightLb":10,"maxVolumeCuFt":10,"status":"Available"}],
          "packages":[
            {"id":"PKG-1001","destination":"X","weightLb":1,"volumeCuFt":1,"type":"Standard","routeId":"R1","depthMinutes":5},
            {"id":"PKG-1001","destination":"X","weightLb":1,"volumeCuFt":1,"type":"Standard","routeId":"R1","depthMinutes":5},
            {"id":"PKG-1002","destination":"X","weightLb":1,"volumeCuFt":1,"type":"Express","routeId":"R1","depthMinutes":5}]}
        """;
        var r = new DispatchDataService().Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        Assert.False(r.IsSuccess);
        Assert.Contains(r.Errors, e => e.Contains("already exists"));
        Assert.Contains(r.Errors, e => e.Contains("deadline"));
    }

    [Theory]
    [InlineData(0, 1, 5)]
    [InlineData(1, 0, 5)]
    [InlineData(-1, 1, 5)]
    [InlineData(1, 1, 0)]
    public void ValidatePackage_RejectsNonPositiveNumbers(double lb, double cuFt, int depth)
    {
        var svc = new DispatchDataService();
        var p = TestData.Package(lb: lb, cuFt: cuFt, depth: depth);
        Assert.False(svc.ValidatePackage(p, Array.Empty<Package>(), Seed.Routes).IsSuccess);
    }

    [Fact]
    public void ValidatePackage_RejectsBadIdUnknownRouteAndMissingDestination()
    {
        var svc = new DispatchDataService();
        Assert.False(svc.ValidatePackage(TestData.Package(id: "X1"), Array.Empty<Package>(), Seed.Routes).IsSuccess);
        Assert.False(svc.ValidatePackage(TestData.Package(route: "R9"), Array.Empty<Package>(), Seed.Routes).IsSuccess);
        Assert.False(svc.ValidatePackage(TestData.Package() with { Destination = " " }, Array.Empty<Package>(), Seed.Routes).IsSuccess);
        Assert.True(svc.ValidatePackage(TestData.Package(), Array.Empty<Package>(), Seed.Routes).IsSuccess);
    }

    [Fact]
    public void ValidatePackage_EditAllowsExistingId_AddRejectsIt()
    {
        var svc = new DispatchDataService();
        var existing = Seed.Packages[0];
        Assert.False(svc.ValidatePackage(existing, Seed.Packages, Seed.Routes, isNew: true).IsSuccess);
        Assert.True(svc.ValidatePackage(existing, Seed.Packages, Seed.Routes, isNew: false).IsSuccess);
    }

    [Fact]
    public void ValidateVehicle_RejectsMissingRoutesAndNonPositiveCapacity()
    {
        var svc = new DispatchDataService();
        var good = TestData.Vehicle("VH-09");
        Assert.True(svc.ValidateVehicle(good, Array.Empty<Vehicle>(), Seed.Routes).IsSuccess);
        Assert.False(svc.ValidateVehicle(good with { ServiceRouteIds = Array.Empty<string>() }, Array.Empty<Vehicle>(), Seed.Routes).IsSuccess);
        Assert.False(svc.ValidateVehicle(good with { MaxWeightLb = 0 }, Array.Empty<Vehicle>(), Seed.Routes).IsSuccess);
        Assert.False(svc.ValidateVehicle(good with { MaxVolumeCuFt = 0 }, Array.Empty<Vehicle>(), Seed.Routes).IsSuccess);
        Assert.False(svc.ValidateVehicle(good, Seed.Vehicles.Append(good), Seed.Routes).IsSuccess);
    }
}
