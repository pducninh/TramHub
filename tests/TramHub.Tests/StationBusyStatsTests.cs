using TramHub.Core.Loyalty;
using Xunit;

namespace TramHub.Tests;

public class StationBusyStatsTests
{
    private static readonly DateTime D = new(2026, 12, 18);

    [Fact]
    public void Counts_cars_per_hour_peak_and_occupancy()
    {
        var p = new List<BusyInterval>
        {
            new(D.AddHours(20), D.AddHours(21)),
            new(D.AddHours(20).AddMinutes(30), D.AddHours(21).AddMinutes(30)),
            new(D.AddHours(20).AddMinutes(45), D.AddHours(21)),
            new(D.AddHours(8), D.AddHours(9)),
        };
        var r = StationBusyStats.Compute(p, D, 1, soCong: 4);
        Assert.Equal(3, r.CaoDiem);
        Assert.Equal(20, r.GioCaoDiem);
        Assert.Equal(1.75, r.TheoGio[20]);
        Assert.Equal(1, r.TheoGio[8]);
        Assert.Equal(4, r.SoPhien);
        // 3.25 giờ-xe / (4 cổng × 24 giờ)
        Assert.Equal(3.4, r.TyLeLapDay);
    }

    [Fact]
    public void Back_to_back_sessions_are_not_counted_as_concurrent_and_overnight_splits()
    {
        var p = new List<BusyInterval>
        {
            new(D.AddHours(23), D.AddDays(1).AddHours(1)),
            new(D.AddDays(1).AddHours(1), D.AddDays(1).AddHours(2)),
            new(D.AddDays(1).AddHours(5), D.AddDays(1).AddHours(6)),
        };
        var all = StationBusyStats.ComputeAll(p, null);
        var mot = all.Single(x => x.SoNgay == 1);
        Assert.Equal(D.AddDays(1), mot.DenNgay);
        Assert.Equal(1, mot.CaoDiem);
        Assert.Equal(1, mot.TheoGio[0]);
        Assert.Equal(0, mot.TheoGio[23]); // phần trước nửa đêm thuộc ngày trước
        Assert.Null(mot.TyLeLapDay);
    }

    [Fact]
    public void Too_few_sessions_hides_the_block()
    {
        Assert.Empty(StationBusyStats.ComputeAll([new(D.AddHours(1), D.AddHours(2))], 2));
    }
}

public class StationEnergyFillTests
{
    private static readonly DateTime D = new(2026, 12, 18);

    [Fact]
    public void Energy_fill_uses_kwh_over_capacity_and_splits_kwh_at_period_edge()
    {
        var p = new List<BusyInterval>
        {
            new(D.AddHours(10), D.AddHours(11), 100m),
            new(D.AddHours(-1), D.AddHours(1), 60m), // nửa phiên trong ngày → 30 kWh
            new(D.AddHours(12), D.AddHours(13), 110m),
        };
        var r = StationBusyStats.Compute(p, D, 1, 5, congSuatKw: 500);
        Assert.Equal(240, r.TongKwh);
        Assert.Equal(2, r.LapDayTheoDien); // 240 / (500 × 24)
        Assert.False(r.CongSuatUocTinh);
    }

    [Fact]
    public void Capacity_prefers_declared_total_then_estimates()
    {
        Assert.Equal((500d, false), StationCapacity.Of(500, 5, 120));
        Assert.Equal((600d, true), StationCapacity.Of(null, 5, 120));
        Assert.Equal(((double?)null, false), StationCapacity.Of(null, 5, null));
    }
}
