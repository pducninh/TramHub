using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Discovery;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;

namespace TramHub.Tests;

/// <summary>Thể lệ tích điểm tự dựng từ cấu hình của chủ đầu tư.</summary>
public class ProgramTermsTests
{
    private static readonly DateTime HomNay = new(2027, 1, 2);

    private static PointRateRule Muc(int id, string ten, decimal diem, int? tram = null, decimal? kw = null, int uuTien = 1, DateTime? tu = null, DateTime? den = null, bool bat = true) =>
        new() { Id = id, TenantId = 1, Ten = ten, DiemMoiKwh = diem, StationId = tram, CongSuatKw = kw, UuTien = uuTien, TuNgay = tu, DenNgay = den, DangBat = bat, TuGio = new(9, 0, 0), DenGio = new(16, 0, 0) };

    [Fact]
    public void Rates_follow_the_order_used_when_points_are_calculated()
    {
        PointRateRule[] rules =
        [
            Muc(1, "Chung 2", 1.2m, uuTien: 2), Muc(2, "Chung 1", 1.5m, den: HomNay), Muc(3, "Trụ nhanh", 2m, kw: 120),
            Muc(4, "Riêng trạm", 3m, tram: 7), Muc(5, "Trạm ẩn", 9m, tram: 8), Muc(6, "Tắt", 9m, bat: false),
            Muc(7, "Hết hạn", 9m, den: HomNay.AddDays(-1)), Muc(8, "Tết", 2.5m, uuTien: 3, tu: new(2027, 2, 1)),
        ];
        var bang = ProgramTerms.Rates(rules, new Dictionary<int, string> { [7] = "Trạm A" }, HomNay);

        Assert.Equal(["Riêng trạm", "Trụ nhanh", "Chung 1", "Chung 2", "Tết", "Còn lại"], bang.Select(b => b.Ten));
        Assert.Equal("Riêng Trạm A, 09:00–16:00", bang[0].PhamVi);
        Assert.Contains("từ 01/02", bang[4].PhamVi);
        Assert.Equal("1,5 điểm/kWh", bang[2].DiemText);
        // Hai mức cùng khớp: điểm tính thật phải theo mức nằm trên trong bảng.
        Assert.Equal(30, PointRules.Calculate(10, HomNay.AddHours(10), HomNay.AddHours(11), rules, 7, model: "120kW"));
    }

    [Fact]
    public void Without_rules_the_table_shows_the_default_rate()
    {
        var dong = Assert.Single(ProgramTerms.Rates([], new Dictionary<int, string>(), HomNay));
        Assert.Equal("1 điểm/kWh", dong.DiemText);
    }

    [Fact]
    public void Sections_only_promise_what_the_owner_turned_on()
    {
        static string Gop(ProgramTermsInput x) => string.Join('\n', ProgramTerms.Sections(x).SelectMany(s => s.Y.Prepend(s.TieuDe)));

        var trong = Gop(new ProgramTermsInput());
        Assert.Contains("không có hạn dùng", trong);
        Assert.Contains($"{ClaimRules.HanGuiNgay} ngày", trong);
        Assert.DoesNotContain("Thưởng", trong);
        Assert.DoesNotContain("Đổi quà", trong);

        var du = Gop(new ProgramTermsInput { HanDiemThang = 18, ThuongGioiThieu = 20, ThuongKichHoat = 10, ThuongLienKetZalo = 30, CoQua = true });
        Assert.Contains("hạn 18 tháng", du);
        Assert.Contains("20 điểm", du);
        Assert.Contains("thưởng 10 điểm", du);
        Assert.DoesNotContain("Zalo", du);   // OA chưa kết nối → không hứa
        Assert.Contains("thưởng 30 điểm", Gop(new ProgramTermsInput { ThuongLienKetZalo = 30, CoZalo = true }));
    }

    [Fact]
    public async Task Page_exists_only_while_a_station_accepts_points()
    {
        var o = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new AppDbContext(o, new FixedTenantContext(null, isSuperAdmin: true));
        db.Tenants.AddRange(
            new Tenant { Id = 1, Ten = "A", Slug = "a", Stations = [new() { Id = 1, MaTram = "A1", TenTram = "Trạm A" }, new() { Id = 2, MaTram = "A2", TenTram = "Trạm ẩn", HienThiCongKhai = false }] },
            new Tenant { Id = 2, Ten = "B", Slug = "b", EnableLoyalty = false, Stations = [new() { Id = 3, MaTram = "B1", TenTram = "Trạm B" }] },
            new Tenant { Id = 3, Ten = "C", Slug = "c" },
            new Tenant { Id = 4, Ten = "D", Slug = "d", HetHan = DateTime.Today.AddDays(-30), Stations = [new() { Id = 4, MaTram = "D1", TenTram = "Trạm D" }] });
        db.Rewards.AddRange(new Reward { TenantId = 1, Ten = "Cà phê", SoDiem = 30 }, new Reward { TenantId = 1, Ten = "Hết", SoDiem = 10, SoLuongCon = 0 },
            new Reward { TenantId = 2, Ten = "Của B", SoDiem = 5 }, new Reward { TenantId = 4, Ten = "Của D", SoDiem = 5 });
        await db.SaveChangesAsync();
        PublicStation[] danhBa =
        [
            new() { Id = 1, MaTram = "A1", TenTram = "Trạm A", TenantId = 1, ChuDauTu = "A", DichVu = [StationService.TichDiem] },
            new() { Id = 4, MaTram = "D1", TenTram = "Trạm D", TenantId = 4, ChuDauTu = "D", DichVu = [StationService.TichDiem] },
        ];

        var a = await ProgramTermsQueries.LoadAsync(db, "a", danhBa, DateTime.Now);
        Assert.Equal("Trạm A", Assert.Single(a!.Tram).TenTram);
        Assert.Equal("Cà phê", Assert.Single(a.Qua).Ten);
        foreach (var slug in new[] { "b", "c", "khong-co", "", null })
            Assert.Null(await ProgramTermsQueries.LoadAsync(db, slug, danhBa, DateTime.Now));

        // Gói quá hạn (chỉ xem): vẫn nhận phiếu, không hứa đổi quà.
        var d = await ProgramTermsQueries.LoadAsync(db, "d", danhBa, DateTime.Now);
        Assert.True(d!.TamNgungDoiQua);
        Assert.Empty(d.Qua);

        Assert.Equal(["a"], await ProgramTermsQueries.SlugsAsync(db, 1));
        Assert.Empty(await ProgramTermsQueries.SlugsAsync(db, 2));
    }
}
