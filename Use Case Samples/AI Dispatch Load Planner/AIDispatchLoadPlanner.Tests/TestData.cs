using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

internal static class TestData
{
    public static SeedData Seed()
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "dispatch-seed.json"));
        var result = new DispatchDataService().Load(stream);
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        return result.Value!;
    }

    public static PlanValidationService Validation() =>
        new(new EligibilityValidationService(), new CapacityCalculationService(), new TimingCalculationService());

    public static DispatchSessionService NewSession(TimeProvider? time = null)
    {
        var session = new DispatchSessionService(Validation(), new EligibilityValidationService(), time);
        session.Initialize(Seed());
        return session;
    }

    /// <summary>The expected "typical" plan: each route on its primary vehicle.</summary>
    public static List<ShipmentAssignment> TypicalSuggestion(SeedData seed)
    {
        var vehicleByRoute = new Dictionary<string, string> { ["R1"] = "VH-01", ["R2"] = "VH-02", ["R3"] = "VH-03" };
        var list = new List<ShipmentAssignment>();
        foreach (var route in seed.Packages.GroupBy(p => p.RouteId))
        {
            var seq = 1;
            foreach (var p in route.OrderBy(p => p.DepthMinutes))
                list.Add(new ShipmentAssignment { PackageId = p.Id, VehicleId = vehicleByRoute[route.Key], StopSequence = seq++ });
        }
        return list;
    }

    public static Vehicle Vehicle(string id = "VH-T", double lb = 100, double cuFt = 100, string route = "R1",
        TimeSpan? departure = null, params VehicleCapability[] caps) => new()
    {
        Id = id, Name = id, ServiceRouteIds = new[] { route }, MaxWeightLb = lb, MaxVolumeCuFt = cuFt,
        DepartureTime = departure ?? new TimeSpan(8, 0, 0), Capabilities = caps
    };

    public static Package Package(string id = "PKG-0001", double lb = 10, double cuFt = 1, PackageType type = PackageType.Standard,
        string route = "R1", int depth = 10, TimeSpan? deadline = null) => new()
    {
        Id = id, Destination = "Dallas, TX", WeightLb = lb, VolumeCuFt = cuFt, Type = type, RouteId = route,
        DepthMinutes = depth, ExpressDeadline = deadline
    };
}
