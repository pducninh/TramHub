using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Tests;

/// <summary>Báo cáo hợp nhất chuỗi: kỳ, so kỳ trước, chia chi phí chung, gom tỉnh, cảnh báo, gom số liệu theo ngày kết thúc phiên.</summary>
public class ChainReportTests
{
    private static StationMetrics M(int id, string ten, string? tinh, decimal sac, int phien = 0, int tichDiem = 0) =>
        new() { StationId = id, TenTram = ten, TinhThanh = tinh, DoanhThuSac = sac, SoPhien = phien, PhienTichDiem = tichDiem };

    private static CashEntry Chi(int? tram, decimal tien) =>
        new() { Ngay = new DateTime(2026, 11, 5), DanhMuc = CashCategory.TienDien, Loai = CashKind.Chi, StationId = tram, SoTien = tien };

    [Fact]
    public void Period_ends_with_selected_month_and_previous_is_adjacent()
    {
        var (tu, den, truoc) = ChainReport.Period(new DateTime(2026, 11, 20), 3);
        Assert.Equal(new DateTime(2026, 9, 1), tu);
        Assert.Equal(new DateTime(2026, 12, 1), den);
        Assert.Equal(new DateTime(2026, 6, 1), truoc);
        Assert.Equal(new DateTime(2026, 11, 1), ChainReport.Period(new DateTime(2026, 11, 1), 7).Tu); // độ dài lạ → 1 tháng
    }

    [Fact]
    public void Change_is_null_without_baseline()
    {
        Assert.Null(ChainReport.Change(100, 0));
        Assert.Null(ChainReport.Change(100, null));
        Assert.Equal(-25m, ChainReport.Change(75, 100));
        Assert.Equal(200m, ChainReport.Change(100, -100)); // từ lỗ 100 lên lãi 100
    }

    [Fact]
    public void Build_splits_shared_costs_groups_by_province_and_flags()
    {
        var (tu, den, truoc) = ChainReport.Period(new DateTime(2026, 11, 1), 1);
        var ky = new List<StationMetrics>
        {
            M(1, "A", "Hà Nội", 1_000_000, phien: 50, tichDiem: 2),
            M(2, "B", "Hà Nội", 500_000, phien: 10, tichDiem: 5),
            M(3, "C", null, 3_000_000, phien: 30, tichDiem: 15),
        };
        var kyTruoc = new List<StationMetrics> { M(1, "A", "Hà Nội", 2_000_000), M(2, "B", "Hà Nội", 500_000), M(3, "C", null, 3_000_000) };
        var r = ChainReport.Build(tu, den, truoc, ky, [Chi(2, 400_000), Chi(null, 300_000)], kyTruoc, []);

        Assert.Equal(["C", "A", "B"], r.Rows.Select(x => x.Ky.TenTram));
        var b = r.Rows.Single(x => x.Ky.StationId == 2).Ky;
        Assert.Equal(500_000, b.Chi); // 400.000 riêng + 300.000 / 3
        Assert.Equal(700_000, r.Tong.Chi); // tổng đúng sổ
        Assert.Equal(4_500_000 - 700_000, r.Tong.LaiLo);

        var a = r.Rows.Single(x => x.Ky.StationId == 1);
        Assert.Equal(-50m, a.TangDoanhThu);
        Assert.Contains(a.CanhBao, c => c.StartsWith("Doanh thu giảm 50"));
        Assert.Contains(a.CanhBao, c => c.StartsWith("Ít khách tích điểm")); // 4% với 50 phiên
        Assert.Empty(r.Rows.Single(x => x.Ky.StationId == 2).CanhBao); // 10 phiên: chưa đủ để xét tỷ lệ

        Assert.Equal(2, r.TheoTinh.Count);
        var hn = r.TheoTinh.Single(g => g.TinhThanh == "Hà Nội");
        Assert.Equal(2, hn.SoTram);
        Assert.Equal(1_500_000, hn.Tong.DoanhThuSac);
        Assert.Contains(r.TheoTinh, g => g.TinhThanh == ChainReport.ChuaRoTinh);
        Assert.NotEmpty(ChainReport.ToExcel(r, "Chuỗi thử"));
    }

    [Fact]
    public void Alerts_for_loss_no_sessions_incidents_and_low_rating()
    {
        var m = new StationMetrics { StationId = 1, TenTram = "A", Chi = 100, SuCoDangMo = 2, SoDanhGia = 4, SaoTrungBinh = 2.5m };
        var a = ChainReport.Alerts(m, new StationMetrics { SoPhien = 10 });
        Assert.Contains("Đang lỗ", a);
        Assert.Contains("Không có phiên sạc (chưa nhập Excel?)", a);
        Assert.Contains("2 sự cố chưa xong", a);
        Assert.Contains(a, x => x.StartsWith("Đánh giá thấp"));
    }

    [Fact]
    public async Task Metrics_use_session_end_day_and_confirmed_claims()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db = new SystemDbFactory(options).Create();
        db.Tenants.Add(new Tenant { Id = 1, Ten = "Chuỗi" });
        var st = new Station { Id = 1, TenantId = 1, MaTram = "A1", TenTram = "A", TinhThanh = "Hà Nội" };
        db.Stations.Add(st);
        var nov = new DateTime(2026, 11, 1);
        db.ChargingSessions.AddRange(
            // bắt đầu 31/10 23h, kết thúc 1/11 → thuộc tháng 11
            new ChargingSession { Id = 1, TenantId = 1, StationId = 1, MaPhien = "P1", BatDau = nov.AddHours(-1), KetThuc = nov.AddHours(1), Kwh = 20, TongTien = 80_000 },
            new ChargingSession { Id = 2, TenantId = 1, StationId = 1, MaPhien = "P2", BatDau = nov.AddDays(3), KetThuc = nov.AddDays(3).AddHours(1), Kwh = 10, TongTien = 40_000 },
            new ChargingSession { Id = 3, TenantId = 1, StationId = 1, MaPhien = "P3", BatDau = nov.AddDays(-5), KetThuc = nov.AddDays(-5).AddHours(1), Kwh = 99, TongTien = 1 });
        db.PointClaims.AddRange(
            new PointClaim { TenantId = 1, StationId = 1, CustomerId = 7, MaPhien = "P1", SessionId = 1, TrangThai = ClaimStatus.DaXacNhan, DiemCong = 20 },
            new PointClaim { TenantId = 1, StationId = 1, CustomerId = 8, MaPhien = "P2", SessionId = 2, TrangThai = ClaimStatus.TuChoi });
        await db.SaveChangesAsync();

        var m = Assert.Single(await ChainMetrics.LoadAsync(db, [st], nov, nov.AddMonths(1), true, default));
        Assert.Equal(2, m.SoPhien);
        Assert.Equal(30, m.Kwh);
        Assert.Equal(120_000, m.DoanhThuSac);
        Assert.Equal(1, m.PhienTichDiem);
        Assert.Equal(20, m.DiemCong);
        Assert.Equal(50m, m.TyLeTichDiem);
    }
}
