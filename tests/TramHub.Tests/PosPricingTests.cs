using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Đợt 2 bán hàng: size / topping / ghi chú, giảm giá, mã, giờ vàng, phụ thu.</summary>
public class PosPricingTests
{
    private static readonly PosActor Lan = new("Lan", "u1");
    private static readonly DateTime Thu5 = new(2026, 12, 31, 14, 30, 0);

    private static PosProduct Mon(int? shop = null)
    {
        PosOptionGroup G(int id, bool nhieu, bool batBuoc, params PosOption[] xs) => new() { Id = id, ShopId = shop, Ten = id == 1 ? "Size" : "Topping", ChonNhieu = nhieu, BatBuoc = batBuoc, ThuTu = id, Options = [.. xs] };
        var size = G(1, false, true, new PosOption { Id = 11, Ten = "M" }, new PosOption { Id = 12, Ten = "L", GiaThem = 5000 });
        var top = G(2, true, false, new PosOption { Id = 21, Ten = "Trân châu", GiaThem = 5000 }, new PosOption { Id = 22, Ten = "Thạch", GiaThem = 3000 }, new PosOption { Id = 23, Ten = "Kem", GiaThem = 9000, DangBan = false });
        return new PosProduct { Id = 1, Ten = "Trà sữa", Gia = 25000, ShopId = shop, TuyChon = [new() { Group = top }, new() { Group = size }] };
    }

    [Fact]
    public void Options_add_price_in_group_order()
    {
        var (loi, them, ten) = PosOptionRules.Resolve(Mon(), [22, 21, 12]);
        Assert.Null(loi);
        Assert.Equal(13000, them);
        Assert.Equal("L, Trân châu, Thạch", ten);
    }

    [Theory]
    [InlineData(new int[0], "Chọn Size")]            // thiếu nhóm bắt buộc
    [InlineData(new[] { 11, 12 }, "chỉ chọn một")]   // hai size
    [InlineData(new[] { 11, 23 }, "vừa thay đổi")]   // topping đang hết
    [InlineData(new[] { 11, 99 }, "vừa thay đổi")]   // lựa chọn lạ
    public void Bad_options_are_refused(int[] chon, string loi) => Assert.Contains(loi, PosOptionRules.Resolve(Mon(), chon).Loi);

    [Fact]
    public void Group_of_another_seller_or_fully_sold_out_is_ignored()
    {
        var p = Mon();
        p.TuyChon[1].Group!.Options.ForEach(o => o.DangBan = false);   // hết mọi size → không chặn bán
        Assert.Null(PosOptionRules.Resolve(p, []).Loi);
        p = Mon(shop: 5);
        p.ShopId = 6;
        Assert.Empty(PosOptionRules.Groups(p));
    }

    [Fact]
    public void Cart_merges_only_identical_lines()
    {
        var c = PosCart.From([new(1, 1, [12, 21], " ít  đá "), new(1, 2, [21, 12, 12], "ít đá"), new(1, 1, [12]), new(1, 0, [12])])!;
        Assert.Equal([3, 1], c.Items.Select(i => i.Qty));
        Assert.Null(PosCart.From(Enumerable.Range(1, PosRules.MaxLines + 1).Select(i => new PosCartItem(i, 1))));
    }

    private static PosOrder Don(decimal gia, int sl = 1, int id = 1) => new()
    {
        Id = id, StationId = 3, TaoLuc = Thu5, TongTien = gia * sl, Lines = [new() { Id = id * 10, ProductId = 1, TenMon = "A", DonGia = gia, SoLuong = sl }],
    };

    private static PosPromotion Km(int id, int? pt = null, decimal? st = null, bool phu = false, string? ma = null) => new() { Id = id, Ten = "KM" + id, PhanTram = pt, SoTien = st, LaPhuThu = phu, Ma = ma };

    [Fact]
    public void Best_automatic_discount_then_surcharge_on_the_reduced_amount()
    {
        var o = Don(50000, 2);
        PosPriceRules.Reprice(o, [Km(1, pt: 10), Km(2, st: 20000), Km(3, pt: 10, phu: true), Km(4, pt: 90, ma: "VIP")]);
        Assert.Equal((20000m, "KM2", 8000m, 88000m), (o.GiamGia, o.LyDoGiam, o.PhuThu, o.TongTien));
        Assert.Equal(100000, o.TienHang);
    }

    [Fact]
    public void Entered_code_beats_automatic_and_manual_beats_all()
    {
        var o = Don(100000);
        PosPromotion[] ct = [Km(1, pt: 50), Km(2, pt: 10, ma: "VIP")];
        o.KhuyenMaiId = 2;
        PosPriceRules.Reprice(o, ct);
        Assert.Equal(90000, o.TongTien);
        o.GiamPhanTram = 5;
        PosPriceRules.Reprice(o, ct);
        Assert.Equal(95000, o.TongTien);
    }

    [Theory]
    [InlineData(33000, 10, 3000)]    // 3.300 → tròn xuống 500 đ
    [InlineData(37000, 10, 3500)]
    [InlineData(29000, 100, 29000)]
    public void Percent_rounds_down(int tien, int pt, int giam) => Assert.Equal(giam, PosPriceRules.Percent(tien, pt));

    [Fact]
    public void Cap_minimum_station_and_shop_are_respected()
    {
        var p = Km(1, pt: 50);
        p.ToiDa = 30000;
        p.DonToiThieu = 80000;
        Assert.Equal(0, PosPriceRules.Amount(p, 79999));
        Assert.Equal(30000, PosPriceRules.Amount(p, 100000));
        p.StationId = 99;
        var o = Don(100000);
        PosPriceRules.Reprice(o, [p]);
        Assert.Equal(100000, o.TongTien);
        (p.StationId, p.ShopId) = (null, 7);
        PosPriceRules.Reprice(o, [p]);
        Assert.Equal(100000, o.TongTien);
    }

    [Fact]
    public void Time_window_can_cross_midnight_and_keeps_the_starting_day()
    {
        var p = Km(1, pt: 10);
        (p.TuPhut, p.DenPhut, p.Thu) = (22 * 60, 2 * 60, 1 << (int)DayOfWeek.Thursday);
        p.DenNgay = Thu5.Date;
        Assert.False(PosPriceRules.IsActive(p, Thu5));
        Assert.True(PosPriceRules.IsActive(p, Thu5.Date.AddHours(23)));
        Assert.True(PosPriceRules.IsActive(p, Thu5.Date.AddHours(25)));    // 1 giờ sáng thứ Sáu
        Assert.False(PosPriceRules.IsActive(p, Thu5.Date.AddHours(26)));
        Assert.False(PosPriceRules.IsActive(p, Thu5.Date.AddHours(1)));    // 1 giờ sáng thứ Năm = khung thứ Tư
        Assert.True(PosPriceRules.IsActive(new PosPromotion { DenNgay = Thu5.Date }, Thu5));
        Assert.False(PosPriceRules.IsActive(new PosPromotion { TuNgay = Thu5.Date.AddDays(1) }, Thu5));
    }

    [Fact]
    public void Split_and_merge_keep_the_total()
    {
        foreach (var (a, b, giam, phu) in new[] { (33000m, 47000m, 7777m, 1300m), (10000m, 90000m, 100000m, 0m), (25000m, 25000m, 500m, 500m), (1000m, 99000m, 99999m, 3000m) })
        {
            var cu = new PosOrder { GiamGia = giam, LyDoGiam = "Khách quen", PhuThu = phu, TongTien = a + b - giam + phu, Lines = [new() { DonGia = a, SoLuong = 1 }] };
            var moi = new PosOrder { Lines = [new() { DonGia = b, SoLuong = 1 }] };
            PosPriceRules.SplitPrice(cu, moi);
            Assert.Equal(a + b - giam + phu, cu.TongTien + moi.TongTien);
            Assert.True(cu.TongTien >= 0 && moi.TongTien >= 0 && cu.TienHang == a && moi.TienHang == b);
        }
        var x = Don(50000);
        PosPriceRules.Freeze(x, 5000, "Giờ vàng");
        x.TongTien = 45000;
        var y = Don(30000, id: 2);
        var chung = PosTableRules.Merge([x, y]);
        Assert.Equal((75000m, 5000m, 80000m), (chung.TongTien, chung.GiamGia, chung.TienHang));
        PosPriceRules.Reprice(chung, []);
        Assert.Equal(75000, chung.TongTien);
    }

    [Theory]
    [InlineData("tet 10", "TET10")]
    [InlineData("ab", null)]
    [InlineData("tết10", null)]
    public void Codes_are_normalised(string ma, string? mong) => Assert.Equal(mong, PosPriceRules.NormalizeCode(ma));

    // ---------- Nghiệp vụ ----------

    private readonly SystemDbFactory _dbf = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private PosService Service() => new(new WalletService(_dbf, TimeProvider.System), NullLogger<PosService>.Instance);
    private const int Chu = 1;

    private async Task<(AppDbContext Db, Station St, int Tra, int L)> SeedAsync()
    {
        var db = _dbf.Create();
        var st = new Station { TenantId = Chu, MaTram = "C.A", TenTram = "A" };
        var tra = new PosProduct { TenantId = Chu, Ten = "Trà", Gia = 40000 };
        var g = new PosOptionGroup { TenantId = Chu, Ten = "Size", BatBuoc = true, Options = [new() { TenantId = Chu, Ten = "M" }, new() { TenantId = Chu, Ten = "L", GiaThem = 10000, ThuTu = 1 }] };
        db.AddRange(new Tenant { Id = Chu, Ten = "Chủ", EnablePos = true }, st, tra, g);
        await db.SaveChangesAsync();
        db.PosProductOptions.Add(new PosProductOption { TenantId = Chu, ProductId = tra.Id, GroupId = g.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return (db, st, tra.Id, g.Options[1].Id);
    }

    [Fact]
    public async Task Order_snapshots_options_note_and_discount()
    {
        var (db, st, tra, l) = await SeedAsync();
        await using var _ = db;
        db.PosPromotions.Add(new PosPromotion { TenantId = Chu, Ten = "Giờ vàng", PhanTram = 10 });
        await db.SaveChangesAsync();
        Assert.False((await Service().CreateAsync(db, st, null, PosCart.From([new(tra, 1)]), PosOrderSource.TaiQuay, null, null, null)).Ok);
        var r = await Service().CreateAsync(db, st, null, PosCart.From([new(tra, 2, [l], "ít đá")]), PosOrderSource.TaiQuay, null, null, null);
        Assert.True(r.Ok, r.Error);
        var d = Assert.Single(r.Value!.Lines);
        Assert.Equal((50000m, "L", "ít đá"), (d.DonGia, d.TuyChon, d.GhiChu));
        Assert.Equal((10000m, 90000m), (r.Value.GiamGia, r.Value.TongTien));
        Assert.Equal("Trà (L) – ít đá", PosOptionRules.FullName(d));
        // Bớt một ly: giảm giá tính lại theo phần còn lại.
        var b = await PosService.ReduceLineAsync(db, r.Value.Id, d.Id, 1, "Khách đổi", Lan);
        Assert.Equal(45000, b.Value!.TongTien);
    }

    [Fact]
    public async Task Manual_discount_needs_reason_respects_limit_and_is_logged()
    {
        var (db, st, tra, l) = await SeedAsync();
        await using var _ = db;
        var o = (await Service().CreateAsync(db, st, null, PosCart.From([new(tra, 2, [l])]), PosOrderSource.TaiQuay, null, null, null)).Value!;
        Assert.False((await PosService.DiscountAsync(db, o.Id, 10, null, " ", Lan, null)).Ok);
        Assert.False((await PosService.DiscountAsync(db, o.Id, 10, null, "Quen", Lan, 0)).Ok);
        Assert.False((await PosService.DiscountAsync(db, o.Id, 11, null, "Quen", Lan, 10)).Ok);
        Assert.False((await PosService.DiscountAsync(db, o.Id, null, 10001, "Quen", Lan, 10)).Ok);
        Assert.False((await PosService.DiscountAsync(db, o.Id, null, 100001, "Quen", Lan, null)).Ok);
        Assert.Empty(db.PosVoids);
        var r = await PosService.DiscountAsync(db, o.Id, 10, null, "Quen", Lan, 10);
        Assert.Equal(90000, r.Value!.TongTien);
        var v = Assert.Single(db.PosVoids);
        Assert.Equal((PosVoidKind.GiamGia, 10000m, "Lan"), (v.Viec, v.SoTien, v.NguoiLam));
        Assert.Equal(100000, (await PosService.ClearDiscountAsync(db, o.Id)).Value!.TongTien);
    }

    [Fact]
    public async Task Code_checks_uses_minimum_and_seller()
    {
        var (db, st, tra, l) = await SeedAsync();
        await using var _ = db;
        db.PosPromotions.AddRange(new PosPromotion { TenantId = Chu, Ten = "Một lần", SoTien = 5000, Ma = "MOT", SoLuot = 1 },
            new PosPromotion { TenantId = Chu, Ten = "Lớn", SoTien = 5000, Ma = "LON", DonToiThieu = 500000 }, new PosPromotion { TenantId = Chu, Ten = "Quán khác", SoTien = 5000, Ma = "QUAN", ShopId = 9 });
        await db.SaveChangesAsync();
        async Task<long> Moi() => (await Service().CreateAsync(db, st, null, PosCart.From([new(tra, 1, [l])]), PosOrderSource.TaiQuay, null, null, null)).Value!.Id;
        var (a, b) = (await Moi(), await Moi());
        Assert.Equal(45000, (await PosService.ApplyCodeAsync(db, a, "mot", Lan)).Value!.TongTien);
        Assert.True((await PosService.ApplyCodeAsync(db, a, "MOT", Lan)).Ok);   // nhập lại trên cùng đơn không tính thêm lượt
        Assert.Contains("hết lượt", (await PosService.ApplyCodeAsync(db, b, "MOT", Lan)).Error);
        Assert.Contains("đơn từ", (await PosService.ApplyCodeAsync(db, b, "LON", Lan)).Error);
        Assert.False((await PosService.ApplyCodeAsync(db, b, "QUAN", Lan)).Ok);
        Assert.True((await Service().CancelAsync(db, a, "Khách về", Lan)).Ok);
        Assert.True((await PosService.ApplyCodeAsync(db, b, "MOT", Lan)).Ok);   // hủy đơn thì trả lại lượt
    }

    [Fact]
    public async Task Merging_never_costs_the_table_more()
    {
        var (db, st, tra, l) = await SeedAsync();
        await using var _ = db;
        var ban = new PosTable { TenantId = Chu, StationId = st.Id, Ten = "Bàn 1", Ma = "abcdefgh" };
        db.AddRange(ban, new PosPromotion { TenantId = Chu, Ten = "Phụ thu đơn lớn", LaPhuThu = true, PhanTram = 10, DonToiThieu = 90000 });
        await db.SaveChangesAsync();
        foreach (var ten in new[] { "An", "Bình" })
            Assert.True((await Service().CreateAsync(db, st, null, PosCart.From([new(tra, 1, [l])]), PosOrderSource.TaiBan, null, null, null, default, ban, ten)).Ok);
        Assert.Equal(100000, (await PosService.MergeTableAsync(db, ban.Id)).Value!.TongTien);
    }

    [Fact]
    public async Task Fully_discounted_order_can_be_closed()
    {
        var (db, st, tra, l) = await SeedAsync();
        await using var _ = db;
        var s = Service();
        var o = (await s.CreateAsync(db, st, null, PosCart.From([new(tra, 1, [l])]), PosOrderSource.TaiQuay, null, null, null)).Value!;
        Assert.Equal(0, (await PosService.DiscountAsync(db, o.Id, 100, null, "Món lỗi", Lan, null)).Value!.TongTien);
        var r = await s.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "Lan", tongDaXem: 0);
        Assert.True(r.Ok, r.Error);
        Assert.Equal(0, r.Value!.TienMat);
    }
}
