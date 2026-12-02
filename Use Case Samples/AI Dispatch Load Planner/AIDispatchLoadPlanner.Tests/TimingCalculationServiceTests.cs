using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;

namespace AIDispatchLoadPlanner.Tests;

public class TimingCalculationServiceTests
{
    private readonly TimingCalculationService _svc = new();
    private readonly TimingConstants _timing = new();
    private static TimeSpan T(int h, int m) => new(h, m, 0);

    [Fact]
    public void LoadingComplete_SumsLoadMinutesFromDockStart()
    {
        var stops = new[]
        {
            TestData.Package("PKG-0001", type: PackageType.Standard),
            TestData.Package("PKG-0002", type: PackageType.Heavy),
            TestData.Package("PKG-0003", type: PackageType.Refrigerated),
        };
        var r = _svc.Calculate(TestData.Vehicle(), stops, _timing);
        Assert.Equal(T(7, 15) + TimeSpan.FromMinutes(3 + 15 + 8), r.LoadingComplete);
    }

    [Fact]
    public void DepartureReady_BoundaryIsInclusive()
    {
        // Heavy x2 = 30 min -> 7:45 AM complete.
        var stops = new[] { TestData.Package("PKG-0001", type: PackageType.Heavy), TestData.Package("PKG-0002", type: PackageType.Heavy) };
        Assert.True(_svc.Calculate(TestData.Vehicle(departure: T(7, 45)), stops, _timing).DepartureReady);
        Assert.False(_svc.Calculate(TestData.Vehicle(departure: T(7, 44)), stops, _timing).DepartureReady);
    }

    [Fact]
    public void Etas_UseDepthAndServiceTime()
    {
        var v = TestData.Vehicle(departure: T(8, 0));
        var stops = new[]
        {
            TestData.Package("PKG-0001", depth: 12),
            TestData.Package("PKG-0002", depth: 22),
            TestData.Package("PKG-0003", depth: 15),
        };
        var r = _svc.Calculate(v, stops, _timing);
        Assert.Equal(T(8, 12), r.Stops[0].Eta);                         // departure + depth
        Assert.Equal(T(8, 12) + TimeSpan.FromMinutes(8 + 10), r.Stops[1].Eta);  // + service + |22-12|
        Assert.Equal(r.Stops[1].Eta + TimeSpan.FromMinutes(8 + 7), r.Stops[2].Eta); // + service + |15-22|
        Assert.Equal(r.Stops[2].Eta + TimeSpan.FromMinutes(8), r.RouteEnd);
        Assert.Equal(new[] { 1, 2, 3 }, r.Stops.Select(s => s.Sequence));
    }

    [Fact]
    public void NoStops_HasNoRouteEnd()
    {
        var r = _svc.Calculate(TestData.Vehicle(), Array.Empty<Package>(), _timing);
        Assert.Null(r.RouteEnd);
        Assert.Empty(r.Stops);
        Assert.False(r.ExceedsShiftEnd);
        Assert.True(r.DepartureReady);
    }

    [Theory]
    [InlineData(24, ExpressTiming.OnTime)]   // ETA 8:24, deadline 8:40 -> 16 min margin
    [InlineData(25, ExpressTiming.AtRisk)]   // 15 min margin
    [InlineData(40, ExpressTiming.AtRisk)]   // arrives exactly at the deadline
    [InlineData(41, ExpressTiming.Late)]
    public void Express_Classification(int depth, ExpressTiming expected)
    {
        var p = TestData.Package(type: PackageType.Express, depth: depth, deadline: T(8, 40) - TimeSpan.FromMinutes(0));
        var r = _svc.Calculate(TestData.Vehicle(departure: T(8, 0)), new[] { p }, _timing);
        Assert.Equal(expected, r.Stops[0].ExpressTiming);
    }

    [Fact]
    public void NonExpress_IsNotApplicable()
        => Assert.Equal(ExpressTiming.NotApplicable,
            _svc.Calculate(TestData.Vehicle(), new[] { TestData.Package() }, _timing).Stops[0].ExpressTiming);

    [Fact]
    public void ShiftEnd_Exceeded_WhenRouteEndsAfter5Pm()
    {
        var late = _svc.Calculate(TestData.Vehicle(departure: T(16, 40)), new[] { TestData.Package(depth: 10) }, _timing);
        Assert.Equal(T(16, 58), late.RouteEnd);
        Assert.False(late.ExceedsShiftEnd);
        var over = _svc.Calculate(TestData.Vehicle(departure: T(16, 55)), new[] { TestData.Package(depth: 10) }, _timing);
        Assert.True(over.ExceedsShiftEnd);
    }

    [Theory]
    [InlineData(0, 0, "12:00 AM")]
    [InlineData(8, 0, "8:00 AM")]
    [InlineData(12, 5, "12:05 PM")]
    [InlineData(17, 0, "5:00 PM")]
    [InlineData(23, 59, "11:59 PM")]
    public void TimeFormat_Uses12Hour(int h, int m, string expected)
    {
        Assert.Equal(expected, TimeFormat.Format(T(h, m)));
        Assert.True(TimeFormat.TryParse(expected, out var parsed));
        Assert.Equal(T(h, m), parsed);
    }

    [Fact]
    public void TimeFormat_RejectsGarbage()
    {
        Assert.False(TimeFormat.TryParse("25:00", out _));
        Assert.False(TimeFormat.TryParse("", out _));
        Assert.False(TimeFormat.TryParse(null, out _));
    }
}
