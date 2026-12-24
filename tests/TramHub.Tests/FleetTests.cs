using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Fleet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TramHub.Tests;

/// <summary>Biển số, khách doanh nghiệp (đội xe), hệ số điểm tài xế, loại quà và các thống kê khách / dịch vụ / doanh nghiệp.</summary>
public class FleetTests
{
    // ---------------- Biển số ----------------

    [Theory]
    [InlineData("51k-123.45", "51K12345", "51K-123.45")]
    [InlineData(" 51K 12345 ", "51K12345", "51K-123.45")]
    [InlineData("30A1234", "30A1234", "30A-1234")]
    [InlineData("29LD-123.45", "29LD12345", "29LD-123.45")]
    [InlineData("59-X3 123.45", "59X312345", "59X3-123.45")]
    [InlineData("51đ-123.45", "51D12345", "51D-123.45")]
    public void Plate_is_normalized_and_formatted(string raw, string normalized, string display)
    {
        Assert.Equal(normalized, VehiclePlate.Normalize(raw));
        Assert.Equal(display, VehiclePlate.Format(normalized));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0912345678")]
    [InlineData("5K12345")]
    [InlineData("51K123")]
    public void Invalid_plates_are_rejected(string? raw) => Assert.Null(VehiclePlate.Normalize(raw));

    [Fact]
    public void Plate_mask_hides_middle_digits() => Assert.Equal("51K-***.45", VehiclePlate.Mask("51K12345"));

    // ---------------- Dán danh sách ----------------

    [Fact]
    public void Paste_reads_plates_phones_and_names_from_mixed_lines()
    {
        var r = FleetRules.ParsePaste(
            "51K-123.45\t0912345678\tNguyễn Văn A\n" +
            "51K 678.90, Trần B\n" +
            "0987654321\n" +
            "\n" +
            "dòng rác không có gì");
        Assert.Equal(3, r.Entries.Count);
        Assert.Equal(("51K12345", "0912345678", "Nguyễn Văn A"), (r.Entries[0].BienSo, r.Entries[0].SoDienThoai, r.Entries[0].Ten));
        Assert.Equal("51K67890", r.Entries[1].BienSo);
        Assert.Equal("Trần B", r.Entries[1].Ten);
        Assert.Null(r.Entries[2].BienSo);
        Assert.Equal("0987654321", r.Entries[2].SoDienThoai);
        Assert.Single(r.Loi);
        Assert.Equal(5, r.Loi[0].Dong);
    }

    [Fact]
    public void Paste_reads_plate_and_phone_in_one_cell()
    {
        var r = FleetRules.ParsePaste("51K-123.45 0912345678 Lê C");
        var e = Assert.Single(r.Entries);
        Assert.Equal("51K12345", e.BienSo);
        Assert.Equal("0912345678", e.SoDienThoai);
        Assert.Equal("Lê C", e.Ten);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(7, 3)]
    [InlineData(30, 12)]
    [InlineData(90, 36)]
    public void Suggestion_threshold_scales_with_period(int days, int expected) => Assert.Equal(expected, FleetRules.NguongGoiY(days));

    [Fact]
    public void Multiplier_is_clamped()
    {
        Assert.Equal(1m, FleetRules.ClampHeSo(0.5m));
        Assert.Equal(3m, FleetRules.ClampHeSo(10m));
        Assert.Equal(1.5m, FleetRules.ClampHeSo(1.5m));
    }

    [Fact]
    public void Fleet_index_prefers_plate_over_driver_phone()
    {
        var idx = new FleetIndex([("51K12345", 1)], [("0912345678", 2)]);
        Assert.Equal(1, idx.Resolve("51K12345", "0912345678"));
        Assert.Equal(2, idx.Resolve(null, "0912345678"));
        Assert.Equal(2, idx.Resolve("30A1234", "0912345678"));
        Assert.Null(idx.Resolve("30A1234", "0999999999"));
    }

    // ---------------- Điểm thưởng doanh nghiệp ----------------

    [Fact]
    public void Point_multiplier_raises_points_but_never_lowers_them()
    {
        Assert.Equal(40, PointRules.Calculate(40m, null, null, null));
        Assert.Equal(60, PointRules.Calculate(40m, null, null, null, null, 1.5m));
        Assert.Equal(40, PointRules.Calculate(40m, null, null, null, null, 0.5m));
    }

    // ---------------- Loại quà ----------------

    [Theory]
    [InlineData("Rửa xe miễn phí", RewardCategory.RuaXe)]
    [InlineData("Cà phê sữa đá", RewardCategory.CaPhe)]
    [InlineData("Ly trà sữa", RewardCategory.NuocUong)]
    [InlineData("Nước suối", RewardCategory.NuocUong)]
    [InlineData("Bánh mì thịt", RewardCategory.DoAn)]
    [InlineData("Móc khóa VinFast", RewardCategory.QuaTang)]
    [InlineData("Giảm 10% phí sạc", RewardCategory.Khac)]
    [InlineData("Tặng miễn phí", RewardCategory.Khac)]
    public void Reward_category_is_guessed_from_name(string ten, RewardCategory expected) =>
        Assert.Equal(expected, RewardCategories.Guess(ten));

    // ---------------- Zalo: lệnh "xe" ----------------

    [Theory]
    [InlineData("xe", null)]
    [InlineData("Xe của tôi", null)]
    [InlineData("xe 51k12345", "51K12345")]
    [InlineData("xe 51K-123.45", "51K12345")]
    [InlineData("bs 30A-1234", "30A1234")]
    [InlineData("xe abc", "")]
    public void Zalo_vehicle_command(string text, string? plate)
    {
        var c = ZaloCommandParser.Parse(text);
        Assert.Equal(ZaloCommandKind.Xe, c.Kind);
        Assert.Equal(plate, c.Value);
    }

    // ---------------- CSDL: xe của khách & hệ số tài xế ----------------

    private static SystemDbFactory NewDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new SystemDbFactory(options);
    }

    [Fact]
    public async Task Customer_vehicles_keep_latest_as_current_and_respect_limit()
    {
        var dbf = NewDb();
        await using var db = dbf.Create();
        var c = new Customer { SoDienThoai = "0912345678" };
        db.Customers.Add(c);
        await db.SaveChangesAsync();

        var t = new DateTime(2026, 12, 1, 8, 0, 0);
        for (var i = 0; i < CustomerVehicle.ToiDaMoiKhach; i++)
        {
            Assert.Equal(VehicleUseResult.DaLuu, await CustomerVehicles.UseAsync(db, c, $"51K1234{i}", t.AddMinutes(i), boXeCuNhat: false));
            await db.SaveChangesAsync();
        }
        Assert.Equal("51K12344", await CustomerVehicles.CurrentAsync(db, c.Id));
        Assert.Equal("51K-123.44", c.BienSo);

        // Khách tự thêm khi đã đủ → từ chối; luồng gửi phiếu → bỏ xe cũ nhất.
        Assert.Equal(VehicleUseResult.QuaGioiHan, await CustomerVehicles.UseAsync(db, c, "30A1234", t.AddHours(1), boXeCuNhat: false));
        Assert.Equal(VehicleUseResult.DaLuu, await CustomerVehicles.UseAsync(db, c, "30A1234", t.AddHours(1), boXeCuNhat: true));
        await db.SaveChangesAsync();
        var list = await CustomerVehicles.ListAsync(db, c.Id);
        Assert.Equal(CustomerVehicle.ToiDaMoiKhach, list.Count);
        Assert.Equal("30A1234", list[0].BienSo);
        Assert.DoesNotContain(list, v => v.BienSo == "51K12340");

        // Dùng lại xe cũ → thành xe đang dùng.
        await CustomerVehicles.UseAsync(db, c, "51k-123.42", t.AddHours(2), boXeCuNhat: false);
        await db.SaveChangesAsync();
        Assert.Equal("51K12342", await CustomerVehicles.CurrentAsync(db, c.Id));

        Assert.Equal(VehicleUseResult.KhongHopLe, await CustomerVehicles.UseAsync(db, c, "abc", t, boXeCuNhat: false));
    }

    [Fact]
    public async Task Driver_multiplier_applies_only_to_registered_phone_of_active_company_in_same_tenant()
    {
        var dbf = NewDb();
        await using (var db = dbf.Create())
        {
            db.Tenants.AddRange(new Tenant { Id = 1, Ten = "A" }, new Tenant { Id = 2, Ten = "B" });
            db.FleetCompanies.Add(new FleetCompany
            {
                TenantId = 1, Ten = "Taxi Xanh", HeSoDiem = 1.5m,
                Drivers = [new FleetDriver { TenantId = 1, SoDienThoai = "0912345678" }],
                Vehicles = [new FleetVehicle { TenantId = 1, BienSo = "51K12345" }],
            });
            db.FleetCompanies.Add(new FleetCompany
            {
                TenantId = 1, Ten = "Đã ngưng", HeSoDiem = 2m, DangHoatDong = false,
                Drivers = [new FleetDriver { TenantId = 1, SoDienThoai = "0988888888" }],
            });
            await db.SaveChangesAsync();
        }
        await using var q = dbf.Create();
        Assert.Equal(1.5m, await FleetLookup.MultiplierAsync(q, 1, "0912345678"));
        Assert.Equal(1m, await FleetLookup.MultiplierAsync(q, 2, "0912345678")); // chủ đầu tư khác
        Assert.Equal(1m, await FleetLookup.MultiplierAsync(q, 1, "0988888888")); // doanh nghiệp tạm ngưng
        Assert.Equal(1m, await FleetLookup.MultiplierAsync(q, 1, "0900000000"));
        Assert.Equal(1m, await FleetLookup.MultiplierAsync(q, 1, null));
    }

    // ---------------- Thống kê ----------------

    private static LoyaltyClaimRow Row(long id, int customer, string phone, string? plate, DateTime start, decimal kwh, decimal money = 100_000m, int chargeMin = 40) =>
        new(id, customer, phone, null, plate, 1, id, start.Date, kwh, money, start, start.AddMinutes(chargeMin), start.AddMinutes(chargeMin + 5), (int)kwh);

    [Fact]
    public void Fleet_stats_attribute_sessions_and_suggest_heavy_walk_in_vehicles()
    {
        var d = new DateTime(2026, 12, 1);
        var companies = new List<FleetCompanyInfo> { new(1, "Taxi Xanh", 1.5m, true, ["51K12345", "51K99999"], 1) };
        var index = new FleetIndex([("51K12345", 1), ("51K99999", 1)], [("0911111111", 1)]);
        var claims = new List<LoyaltyClaimRow>
        {
            Row(1, 1, "0900000001", "51K12345", d.AddHours(17), 40m),
            Row(2, 2, "0911111111", null, d.AddDays(1).AddHours(18), 30m),          // tài xế đăng ký, không ghi biển số
            Row(3, 3, "0900000003", "30A1234", d.AddHours(9), 20m),
            Row(4, 3, "0900000003", "30A1234", d.AddDays(1).AddHours(9), 20m),
            Row(5, 3, "0900000003", "30A1234", d.AddDays(2).AddHours(9), 20m),
        };
        var r = FleetStats.Build(d, d.AddDays(6), companies, index, claims, 20, 400m, 2_000_000m,
            new Dictionary<string, DateTime> { ["51K12345"] = d });

        Assert.Equal(2, r.Phien);
        Assert.Equal(70m, r.Kwh);
        Assert.Equal(10, r.TyTrongPhienPhanTram);
        var s = Assert.Single(r.TheoDoanhNghiep);
        Assert.Equal(2, s.XeHoatDong);
        Assert.Equal(1, r.PhienTheoGioDoanhNghiep[17]);
        Assert.Equal(3, r.PhienTheoGioKhachLe[9]);
        var g = Assert.Single(r.GoiY);   // 3 lượt / 7 ngày ≥ ngưỡng 3
        Assert.Equal("30A1234", g.BienSo);
        Assert.Contains(r.XeVangLau, x => x.BienSo == "51K99999" && x.LanCuoi == null);
    }

    [Fact]
    public void Customer_stats_count_new_returning_and_lapsed_customers()
    {
        var d = new DateTime(2026, 12, 1);
        var days = Enumerable.Range(0, 3).Select(i => new ChargingDayTrendStat(d.AddDays(i), 10, 100m, 0, 0, 0, 0, 0, 0)).ToList();
        var claims = new List<LoyaltyClaimRow>
        {
            Row(1, 1, "0900000001", null, d.AddHours(8), 30m),
            Row(2, 1, "0900000001", null, d.AddDays(2).AddHours(8), 30m),
            Row(3, 2, "0900000002", null, d.AddDays(1).AddHours(8), 30m),
        };
        var history = new List<CustomerHistory>
        {
            new(1, d.AddDays(-60), d.AddDays(2), 5, 150m),  // khách cũ
            new(2, d.AddDays(1), d.AddDays(1), 1, 30m),     // khách mới
            new(3, d.AddDays(-100), d.AddDays(-40), 4, 120m), // vắng 42 ngày
        };
        var r = CustomerStats.Build(d, d.AddDays(2), days, claims, history, new PointFlow(90, 30, 0, 500, 3), 2);

        Assert.Equal(30, r.TongPhien);
        Assert.Equal(10, r.TyLeTichDiemPhanTram);
        Assert.Equal(2, r.SoKhach);
        Assert.Equal(1, r.KhachMoi);
        Assert.Equal(1, r.KhachQuayLai);
        Assert.Equal(2, r.KhoangCachSacTrungBinhNgay);
        var lapsed = Assert.Single(r.KhachVangLau);
        Assert.Equal(3, lapsed.CustomerId);
        CustomerStats.AttachLapsedInfo(r, new Dictionary<int, (string, string?)> { [3] = ("0900000003", "Khách C") });
        Assert.Equal("0900000003", r.KhachVangLau[0].SoDienThoai);
    }

    [Fact]
    public void Service_stats_group_redemptions_by_category_and_measure_cross_sell()
    {
        var d = new DateTime(2026, 12, 1);
        var claims = new List<LoyaltyClaimRow>
        {
            Row(1, 1, "0900000001", null, d.AddHours(8), 30m, chargeMin: 50),
            Row(2, 2, "0900000002", null, d.AddHours(9), 30m, chargeMin: 15),
        };
        var redemptions = new List<RedemptionStatRow>
        {
            new(1, 1, RewardCategory.CaPhe, "Cà phê", 30, d.AddHours(8).AddMinutes(10), RedemptionStatus.DaDung, d.AddHours(8).AddMinutes(20)),
            new(2, 2, RewardCategory.RuaXe, "Rửa xe", 100, d.AddHours(9), RedemptionStatus.ChuaDung, null),
            new(3, 2, RewardCategory.CaPhe, "Cà phê", 30, d.AddHours(20), RedemptionStatus.HetHan, null),
        };
        var extra = new List<ExtraServiceRow> { new(null, d.AddHours(10), "Rửa xe", 50_000m) };
        var r = ServiceStats.Build(d, d, 20, redemptions, extra, coRuaXe: true, claims);

        var cafe = Assert.Single(r.TheoLoai, x => x.Loai == RewardCategory.CaPhe);
        Assert.Equal(2, cafe.LuotDoi);
        Assert.Equal(1, cafe.DaDung);
        Assert.Equal(1, r.LuotRuaXe);
        Assert.Equal(50_000m, r.DoanhThuRuaXe);
        Assert.Equal(2, r.NgayKhachSac);
        Assert.Equal(1, r.NgayKhachDungThem);
        Assert.Equal(50, r.TyLeDungThemPhanTram);
    }
}
