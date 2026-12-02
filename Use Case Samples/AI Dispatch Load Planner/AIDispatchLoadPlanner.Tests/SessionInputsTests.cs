using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

public class SessionInputsTests
{
    private static Package NewPackage(string id = "PKG-1021") => new()
    {
        Id = id, Destination = "Plano, TX", WeightLb = 10, VolumeCuFt = 2, Type = PackageType.Standard, RouteId = "R2", DepthMinutes = 25
    };

    private static Vehicle NewVehicle(string id = "VH-05") => new()
    {
        Id = id, Name = "Van 5", Color = "Neutral", ServiceRouteIds = new[] { "R1" }, DepartureTime = new TimeSpan(8, 0, 0),
        MaxWeightLb = 100, MaxVolumeCuFt = 20
    };

    [Fact]
    public void AddPackage_AddsAndNotifies()
    {
        var s = TestData.NewSession();
        var changed = 0;
        s.Changed += (_, _) => changed++;
        Assert.True(s.AddPackage(NewPackage()).IsSuccess);
        Assert.Equal(21, s.Session.Packages.Count);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void AddPackage_RejectsDuplicateAndInvalid_WithoutChange()
    {
        var s = TestData.NewSession();
        Assert.False(s.AddPackage(NewPackage("PKG-1001")).IsSuccess);
        Assert.False(s.AddPackage(NewPackage() with { WeightLb = 0 }).IsSuccess);
        Assert.False(s.AddPackage(NewPackage() with { RouteId = "R9" }).IsSuccess);
        Assert.Equal(20, s.Session.Packages.Count);
    }

    [Fact]
    public void UpdatePackage_ReplacesInPlace_AndRejectsUnknownOrInvalid()
    {
        var s = TestData.NewSession();
        var original = s.Session.Packages.First(p => p.Id == "PKG-1001");
        Assert.True(s.UpdatePackage(original with { WeightLb = 99 }).IsSuccess);
        Assert.Equal(99, s.Session.Packages.Single(p => p.Id == "PKG-1001").WeightLb);
        Assert.Equal("PKG-1001", s.Session.Packages[0].Id);
        Assert.False(s.UpdatePackage(NewPackage("PKG-9999")).IsSuccess);
        Assert.False(s.UpdatePackage(original with { VolumeCuFt = -1 }).IsSuccess);
        Assert.Equal(99, s.Session.Packages.Single(p => p.Id == "PKG-1001").WeightLb);
    }

    [Fact]
    public void RemovePackage_RemovesOrFails()
    {
        var s = TestData.NewSession();
        Assert.True(s.RemovePackage("PKG-1001").IsSuccess);
        Assert.Equal(19, s.Session.Packages.Count);
        Assert.False(s.RemovePackage("PKG-1001").IsSuccess);
    }

    [Fact]
    public void Vehicles_AddUpdateRemove()
    {
        var s = TestData.NewSession();
        Assert.True(s.AddVehicle(NewVehicle()).IsSuccess);
        Assert.False(s.AddVehicle(NewVehicle("VH-01")).IsSuccess);
        Assert.False(s.AddVehicle(NewVehicle("VH-06") with { ServiceRouteIds = Array.Empty<string>() }).IsSuccess);
        Assert.True(s.UpdateVehicle(NewVehicle() with { Name = "Renamed" }).IsSuccess);
        Assert.Equal("Renamed", s.Session.Vehicles.Single(v => v.Id == "VH-05").Name);
        Assert.True(s.RemoveVehicle("VH-05").IsSuccess);
        Assert.False(s.RemoveVehicle("VH-05").IsSuccess);
        Assert.False(s.UpdateVehicle(NewVehicle("VH-77")).IsSuccess);
    }

    [Fact]
    public void Inputs_AreLockedOnceAPlanExists_AndUnlockedByReset()
    {
        var s = TestData.NewSession();
        Assert.False(s.InputsLocked);
        s.ApplySuggestion(TestData.TypicalSuggestion(TestData.Seed()));
        Assert.True(s.InputsLocked);
        Assert.Equal(DispatchSessionService.InputsLockedMessage, s.AddPackage(NewPackage()).FirstError);
        Assert.False(s.UpdatePackage(s.Session.Packages[0] with { WeightLb = 5 }).IsSuccess);
        Assert.False(s.RemovePackage("PKG-1001").IsSuccess);
        Assert.False(s.AddVehicle(NewVehicle()).IsSuccess);
        Assert.False(s.RemoveVehicle("VH-01").IsSuccess);
        Assert.Equal(20, s.Session.Packages.Count);

        s.Reset();
        Assert.False(s.InputsLocked);
        Assert.True(s.AddPackage(NewPackage()).IsSuccess);
    }

    [Fact]
    public void Reset_DiscardsInputEdits()
    {
        var s = TestData.NewSession();
        s.AddPackage(NewPackage());
        s.RemoveVehicle("VH-04");
        s.Reset();
        Assert.Equal(20, s.Session.Packages.Count);
        Assert.Equal(4, s.Session.Vehicles.Count);
    }

    [Fact]
    public void NextIds_AndColour()
    {
        var s = TestData.NewSession();
        Assert.Equal("PKG-1021", s.NextPackageId());
        Assert.Equal("VH-05", s.NextVehicleId());
        Assert.Equal("Neutral", s.NextVehicleColor());
        s.RemoveVehicle("VH-02");
        Assert.Equal("Teal", s.NextVehicleColor());
    }

    [Fact]
    public void RemovingVehicle_LeavesPackagesWithoutEligibleVehicle()
    {
        var s = TestData.NewSession();
        var elig = new EligibilityValidationService();
        var refrigerated = s.Session.Packages.Single(p => p.Id == "PKG-1008");
        Assert.NotEmpty(elig.GetEligibleVehicles(refrigerated, s.Session.Vehicles));
        s.RemoveVehicle("VH-02");
        Assert.Empty(elig.GetEligibleVehicles(refrigerated, s.Session.Vehicles));
    }
}
