using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Tests;

public class TenantIsolationTests
{
    private readonly string _dbName = Guid.NewGuid().ToString();

    private AppDbContext Db(ITenantContext ctx) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options, ctx);

    private static readonly ITenantContext Super = new FixedTenantContext(null, isSuperAdmin: true);
    private static ITenantContext Of(int tenantId) => new FixedTenantContext(tenantId, userId: "u" + tenantId, userName: "Người nhập " + tenantId);

    /// <summary>Hai chủ đầu tư, mỗi bên một trạm.</summary>
    private async Task SeedAsync()
    {
        await using var db = Db(Super);
        db.Tenants.AddRange(new Tenant { Id = 1, Ten = "A" }, new Tenant { Id = 2, Ten = "B" });
        db.Stations.AddRange(
            new Station { Id = 10, TenantId = 1, MaTram = "C.LDO12762", TenTram = "Trạm A" },
            new Station { Id = 20, TenantId = 2, MaTram = "C.HCM00001", TenTram = "Trạm B" });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Each_tenant_sees_only_its_own_stations()
    {
        await SeedAsync();
        await using var a = Db(Of(1));
        await using var anon = Db(new FixedTenantContext(null));
        await using var super = Db(Super);

        Assert.Equal(new[] { "Trạm A" }, await a.Stations.Select(s => s.TenTram).ToArrayAsync());
        Assert.Empty(await anon.Stations.ToListAsync());
        Assert.Equal(2, await super.Stations.CountAsync());
    }

    [Fact]
    public async Task New_records_get_current_tenant_and_cross_tenant_writes_are_blocked()
    {
        await SeedAsync();
        await using var a = Db(Of(1));

        var st = new Station { MaTram = "C.NEW", TenTram = "Mới" };
        a.Stations.Add(st);
        await a.SaveChangesAsync();
        Assert.Equal(1, st.TenantId);

        a.Stations.Add(new Station { TenantId = 2, MaTram = "C.HACK", TenTram = "Ghi sang B" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => a.SaveChangesAsync());
    }

    private static SessionParseResult Parsed(params (string Id, string Tram, DateTime Start, decimal Kwh)[] rows)
    {
        var p = new SessionParseResult();
        var n = 2;
        foreach (var r in rows)
            p.Rows.Add(new SessionRow { RowNumber = n++, MaPhien = r.Id, MaTram = r.Tram, BatDau = r.Start, Kwh = r.Kwh, Model = "SC_60kW_V3" });
        return p;
    }

    [Fact]
    public async Task Import_is_idempotent_and_only_accepts_own_stations()
    {
        await SeedAsync();
        var start = new DateTime(2026, 11, 27, 22, 55, 40);
        var file = Parsed(
            ("6b09a7fb8c33719925584494", "C.LDO12762", start, 35.98m),
            ("6b09621d14694a9d8a4153c5", "C.LDO12762", new DateTime(2026, 11, 27, 17, 57, 33), 17.25m),
            ("6b0978213850c9381591683c", "C.HCM00001", new DateTime(2026, 11, 27, 19, 31, 29), 37.5m), // trạm của B
            ("6b0e7fadba6c7a76b17649e7", "C.UNKNOWN", new DateTime(2026, 12, 1, 15, 5, 1), 47.71m));

        await using (var a = Db(Of(1)))
        {
            var first = await new SessionImportService(a, Of(1)).ImportRowsAsync(file, "phien.xlsx", "sha");
            Assert.Equal(2, first.Batch!.SoMoi);
            Assert.Equal(0, first.Batch.SoTrung);
            Assert.Equal(2, first.Batch.SoLoi);
            Assert.Equal(53.23m, first.Batch.TongKwhMoi);
            Assert.True(first.UnknownStations.ContainsKey("C.HCM00001")); // không lộ là của B
            Assert.True(first.UnknownStations.ContainsKey("C.UNKNOWN"));
            Assert.Contains(first.Errors, e => e.Contains("Dòng 4: mã trạm C.HCM00001"));
            Assert.Contains(first.Errors, e => e.Contains("Dòng 5: mã trạm C.UNKNOWN"));
            Assert.Contains("Lỗi: Dòng 4: mã trạm C.HCM00001", first.Batch.ChiTiet);
        }

        await using (var a = Db(Of(1)))
        {
            var again = await new SessionImportService(a, Of(1)).ImportRowsAsync(file, "phien.xlsx", "sha");
            Assert.Equal(0, again.Batch!.SoMoi);
            Assert.Equal(2, again.Batch.SoTrung);
            Assert.Equal(2, await a.ChargingSessions.CountAsync());
            Assert.Single(await a.Chargers.ToListAsync()); // loại trụ tự thêm 1 lần
            Assert.All(await a.ChargingSessions.ToListAsync(), s => Assert.True(s.MaPhienKhopGio));
        }

        await using (var b = Db(Of(2)))
            Assert.Empty(await b.ChargingSessions.ToListAsync());
    }

    [Fact]
    public async Task Import_keeps_money_when_kwh_is_missing_and_marks_energy_as_unknown()
    {
        await SeedAsync();
        var start = new DateTime(2026, 11, 27, 22, 55, 40);
        var parsed = Parsed(("6b09a7fb8c33719925584494", "C.LDO12762", start, 0m));
        parsed.Rows[0] = parsed.Rows[0] with { ThieuKwh = true, TongTien = 138811m };

        await using var a = Db(Of(1));
        var outcome = await new SessionImportService(a, Of(1)).ImportRowsAsync(parsed, "phien.xlsx", "sha");
        var imported = await a.ChargingSessions.SingleAsync();

        Assert.Equal(1, outcome.Batch!.SoMoi);
        Assert.Equal(0, outcome.Batch.SoLoi);
        Assert.Equal(0m, imported.Kwh);
        Assert.True(imported.ThieuKwh);
        Assert.Equal(138811m, imported.TongTien);
    }

    [Fact]
    public async Task Import_updates_existing_session_overstay_fee_idempotently()
    {
        await SeedAsync();
        const string id = "6b09a7fb8c33719925584494";
        var parsed = Parsed((id, "C.LDO12762", new DateTime(2026, 11, 27, 22, 55, 40), 35.98m));
        parsed.Rows[0] = parsed.Rows[0] with { TongTien = 138811m };
        parsed.PhatQuaGioRows.Add(new SessionPenaltyRow
        {
            RowNumber = 3,
            MaPhien = id,
            MaTram = "C.LDO12762",
            TienPhatQuaGio = 45000m,
        });

        await using (var a = Db(Of(1)))
        {
            var first = await new SessionImportService(a, Of(1)).ImportRowsAsync(parsed, "phien.xlsx", "sha");
            var session = await a.ChargingSessions.SingleAsync();
            Assert.Equal(1, first.Batch!.SoMoi);
            Assert.Equal(45000m, session.TienPhatQuaGio);
            Assert.Contains(first.Warnings, w => w.Contains("dòng phí quá giờ"));
        }

        await using (var a = Db(Of(1)))
        {
            var again = await new SessionImportService(a, Of(1)).ImportRowsAsync(parsed, "phien.xlsx", "sha");
            var session = await a.ChargingSessions.SingleAsync();
            Assert.Equal(0, again.Batch!.SoMoi);
            Assert.Equal(1, again.Batch.SoTrung);
            Assert.Equal(45000m, session.TienPhatQuaGio);
        }
    }

    [Fact]
    public async Task Session_already_owned_by_another_tenant_is_rejected()
    {
        await SeedAsync();
        // B nhập trước một phiên (giả sử trạm bị khai báo nhầm).
        await using (var b = Db(Of(2)))
        {
            var r = await new SessionImportService(b, Of(2)).ImportRowsAsync(
                Parsed(("6b09a7fb8c33719925584494", "C.HCM00001", new DateTime(2026, 11, 27, 22, 55, 40), 35.98m)), "b.xlsx", "x");
            Assert.Equal(1, r.Batch!.SoMoi);
        }

        await using var a = Db(Of(1));
        var outcome = await new SessionImportService(a, Of(1)).ImportRowsAsync(
            Parsed(("6b09a7fb8c33719925584494", "C.LDO12762", new DateTime(2026, 11, 27, 22, 55, 40), 35.98m)), "a.xlsx", "y");

        Assert.Equal(0, outcome.Batch!.SoMoi);
        Assert.Equal(1, outcome.Batch.SoLoi);
        Assert.Contains(outcome.Errors, e => e.Contains("tài khoản khác"));
    }
}
