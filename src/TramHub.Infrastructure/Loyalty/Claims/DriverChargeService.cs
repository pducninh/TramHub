using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Fleet;

namespace TramHub.Infrastructure.Loyalty;

public sealed record DriverChargeSubmission
{
    public required string? Phone { get; init; }
    public required int StationId { get; init; }
    public required byte[] Image { get; init; }

    public int? TenantScope { get; init; }
    public DateTime? GuiLuc { get; init; }
}

public sealed record DriverChargeResult(DriverCharge? Phieu, string? Loi = null, string? TenTram = null, Customer? Customer = null);

/// <summary>
/// Tài xế xe dịch vụ gửi ảnh màn hình trụ hoặc "Lịch sử sạc" không có mã dịch vụ (luồng khách — CSDL hệ thống, tự lọc theo trạm).
/// Chỉ nhận SĐT chủ trạm đã nhập trong doanh nghiệp bật <see cref="FleetCompany.ChoGuiAnhTru"/>.
/// </summary>
public sealed class DriverChargeService
{
    private readonly SystemDbFactory _dbf;
    private readonly IReceiptReader _reader;
    private readonly StorageOptions _storage;
    private readonly ILogger<DriverChargeService> _log;

    public DriverChargeService(SystemDbFactory dbf, IReceiptReader reader, StorageOptions storage, ILogger<DriverChargeService> log)
    {
        _dbf = dbf;
        _reader = reader;
        _storage = storage;
        _log = log;
    }

    /// <summary>Các trạm tài xế này được gửi ảnh màn hình trụ.</summary>
    public async Task<List<StationCandidate>> StationsAsync(string? phone, int? tenantScope, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(phone)) return [];
        await using var db = _dbf.Create();
        var tenants = await FleetLookup.ScreenPhotoDrivers(db).Where(d => d.SoDienThoai == phone).Select(d => d.TenantId).Distinct().ToListAsync(ct);
        return await ClaimService.ActiveStations(db)
            .Where(s => tenants.Contains(s.TenantId) && (tenantScope == null || s.TenantId == tenantScope))
            .OrderBy(s => s.TenTram).ThenBy(s => s.Id)
            .Select(s => new StationCandidate(s.Id, s.TenantId, s.TenTram, s.DiaChi, s.TenNhanDien, s.DonGiaKwh))
            .ToListAsync(ct);
    }

    /// <summary>Trạm của lượt sạc: theo địa chỉ trên ảnh, hoặc trạm duy nhất; null = phải hỏi tài xế.</summary>
    public static StationCandidate? Guess(IReadOnlyList<StationCandidate> trams, string? diaChi) =>
        StationMatcher.Match(diaChi, trams) is { Count: 1 } m ? m[0] : trams.Count == 1 ? trams[0] : null;

    /// <summary>Có chủ đầu tư nào (trong phạm vi) đang nhận ảnh màn hình trụ không — để hiện lối vào.</summary>
    public async Task<bool> AnyAsync(int? tenantId, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await db.FleetCompanies.AnyAsync(c => c.DangHoatDong && c.ChoGuiAnhTru && (tenantId == null || c.TenantId == tenantId), ct);
    }

    public async Task<DriverChargeResult> SubmitAsync(DriverChargeSubmission s, CancellationToken ct = default)
    {
        var now = DateTime.Now;
        if (TextNormalizer.Phone(s.Phone) is not { } phone) return Loi("Số điện thoại chưa đúng. Nhập số di động 10 chữ số.");
        if (s.Image.Length > ImageKinds.MaxBytes || ImageKinds.Detect(s.Image) is not { } kind) return Loi("Ảnh phải là JPG, PNG hoặc WEBP, dưới 8 MB.");

        await using var db = _dbf.Create();
        var station = await ClaimService.ActiveStations(db).FirstOrDefaultAsync(x => x.Id == s.StationId && (s.TenantScope == null || x.TenantId == s.TenantScope), ct);
        if (station == null) return Loi("Trạm không còn tham gia chương trình tích điểm.");
        var driver = await FleetLookup.ScreenPhotoDrivers(db).FirstOrDefaultAsync(d => d.TenantId == station.TenantId && d.SoDienThoai == phone, ct);
        if (driver == null) return Loi("Số này chưa có trong danh sách tài xế của trạm. Nhờ nhân viên trạm thêm số của bạn rồi gửi lại.");

        var sha = Convert.ToHexString(SHA256.HashData(s.Image)).ToLowerInvariant();
        if (await db.DriverCharges.AnyAsync(x => x.AnhSha256 == sha, ct) || await db.PointClaims.AnyAsync(x => x.AnhSha256 == sha, ct))
            return Loi("Ảnh này đã được gửi trước đó.");
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.SoDienThoai == phone, ct);
        if (customer is { DangHoatDong: false }) return Loi("Tài khoản đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");
        var cid = customer?.Id ?? 0;
        if (await db.DriverCharges.CountAsync(x => x.CustomerId == cid && x.GuiLuc >= now.Date, ct) >= DriverChargeRules.ToiDaMoiNgay)
            return Loi($"Hôm nay bạn đã gửi {DriverChargeRules.ToiDaMoiNgay} ảnh. Vui lòng nhờ nhân viên trạm hỗ trợ.");

        var ai = await ReadAsync(db, station.TenantId, s.Image, kind.Mime, now, ct);
        if (ai is { Screen.LaManHinh: false })
            return Loi("Ảnh không phải màn hình trụ sạc hay lịch sử sạc. Chụp trang chi tiết một lượt trong Lịch sử sạc, hoặc màn hình trụ có số kWh khi vừa sạc xong.");
        var lichSu = ai is { Screen.LaLichSu: true } ? ai.Screen : null;
        if (lichSu != null)
        {
            if (DriverChargeRules.CheckHistory(lichSu, now) is { } loi) return Loi(loi);
            if (lichSu.MaPhien is { } ma && await db.PointClaims.AnyAsync(x => x.MaPhien == ma, ct)) return Loi("Lượt sạc này đã được tích điểm trước đó.");
            // Ảnh ghi rõ trạm: gửi nhầm mã QR của trạm khác thì tự chuyển về đúng trạm của cùng chủ đầu tư.
            var theoAnh = StationMatcher.Match(lichSu.DiaChi, await ClaimService.ActiveStations(db)
                .Select(x => new StationCandidate(x.Id, x.TenantId, x.TenTram, x.DiaChi, x.TenNhanDien, x.DonGiaKwh)).ToListAsync(ct));
            if (theoAnh.Count > 0 && theoAnh.All(x => x.Id != station.Id))
            {
                var cung = theoAnh.Where(x => x.TenantId == station.TenantId).ToList();
                if (cung.Count != 1) return Loi($"Ảnh ghi trạm khác, không phải {station.TenTram}. Quét mã QR tại đúng trạm đã sạc rồi gửi lại.");
                station = await ClaimService.ActiveStations(db).FirstAsync(x => x.Id == cung[0].Id, ct);
            }
        }
        else if (ai is { Screen.DangSac: true }) return Loi("Trụ còn đang sạc. Đợi màn hình hiện \"Hoàn thành sạc\" rồi chụp lại.");
        // Không đọc được số kWh vẫn nhận: màn hình trụ đã tắt, tài xế không chụp lại được → nhân viên xem ảnh và chọn phiên.
        var kwh = ai?.Screen.Kwh is { } doc ? Math.Round(doc, 3) : (decimal?)null;

        if (customer == null)
        {
            var moi = await CustomerSignup.CreateAsync(db, phone, driver.HoTen, station.TenantId, ct);
            if (moi.Customer == null) return Loi(moi.Loi ?? "Chưa mở được tài khoản. Vui lòng thử lại.");
            customer = moi.Customer;
        }

        var rel = Path.Combine("receipts", station.TenantId.ToString(), now.ToString("yyyyMM"), $"tx-{Guid.NewGuid():N}{kind.Ext}");
        var full = _storage.Resolve(rel);
        var phieu = new DriverCharge
        {
            TenantId = station.TenantId, StationId = station.Id, CustomerId = customer.Id, GuiLuc = s.GuiLuc ?? now,
            AnhPath = rel, AnhSha256 = sha, AiNhaCungCap = ai?.Provider, AiModel = ai?.Model,
            KwhAi = kwh, Kwh = kwh ?? 0, PhutSac = ai?.Screen.Phut, AnhBatDau = lichSu?.BatDau, AnhMaPhien = lichSu?.MaPhien, CanKiemTra = kwh == null,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, s.Image, ct);
        db.DriverCharges.Add(phieu);
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex)
        {
            TryDelete(full);
            if (ex is not DbUpdateException) throw;
            _log.LogWarning(ex, "Không lưu được phiếu ảnh trụ");
            return Loi("Ảnh này vừa được gửi hoặc hệ thống đang bận. Vui lòng thử lại.");
        }
        return new(phieu, TenTram: station.TenTram, Customer: customer);
    }

    private static DriverChargeResult Loi(string s) => new(null, s);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* bỏ qua */ }
    }

    private async Task<ScreenReadResult?> ReadAsync(AppDbContext db, int tenantId, byte[] image, string mime, DateTime now, CancellationToken ct)
    {
        try
        {
            return await AiReceiptQuota.AllowedAsync(db, tenantId, now, ct) ? await _reader.ReadScreenAsync(image, mime, ct) : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _log.LogError(ex, "Lỗi đọc ảnh màn hình trụ");
            return null;
        }
    }
}

/// <summary>Dò phiên trong Excel và cộng điểm cho phiếu ảnh màn hình trụ. Chạy sau mỗi lần nhập Excel và trong tác vụ nền.</summary>
public static class DriverChargeReconciler
{
    public static async Task<int> MatchAsync(AppDbContext db, int tenantId, DateTime now, CancellationToken ct = default)
    {
        var tu = now.AddDays(-DriverChargeRules.NgayTimLai);
        var pending = await db.DriverCharges.Include(x => x.Customer).Include(x => x.Station)
            .Where(x => x.TenantId == tenantId && x.GuiLuc >= tu
                && (x.TrangThai == DriverChargeStatus.ChoDoiSoat || x.TrangThai == DriverChargeStatus.KhongThay))
            .OrderBy(x => x.GuiLuc).ToListAsync(ct);
        if (pending.Count == 0) return 0;

        var nhan = await db.DriverCharges.Where(x => x.TenantId == tenantId && x.SessionId != null)
            .ToDictionaryAsync(x => x.SessionId!.Value, x => x.CustomerId, ct);
        var doi = 0;
        foreach (var tram in pending.GroupBy(x => x.StationId))
        {
            var den = await db.ChargingSessions.Where(x => x.StationId == tram.Key).MaxAsync(x => (DateTime?)x.BatDau, ct);
            foreach (var p in tram)
            {
                var sessions = await SessionsAsync(db, p, ct);
                var ma = sessions.Select(x => x.MaPhien).ToList();
                var daTich = (await db.PointClaims.IgnoreQueryFilters().Where(c => ma.Contains(c.MaPhien)).Select(c => c.MaPhien).ToListAsync(ct)).ToHashSet();
                // Lượt sạc chính tài xế này đã gửi (VD chụp trụ rồi gửi thêm ảnh lịch sử): báo gửi trùng, không đưa nhân viên xử lý.
                var cuaMinh = sessions.Where(x => nhan.TryGetValue(x.Id, out var kh) && kh == p.CustomerId).ToList();
                daTich.ExceptWith(cuaMinh.Select(x => x.MaPhien));
                var m = DriverChargeRules.Match(p.GuiLuc, p.Kwh, p.PhutSac, p.CanKiemTra, sessions, den, daTich,
                    nhan.Where(x => x.Value != p.CustomerId).Select(x => x.Key).ToHashSet(), p.AnhBatDau, p.AnhMaPhien);
                if (m.Session is { } trung && cuaMinh.Contains(trung)) m = new(DriverChargeStatus.TuChoi);
                if (m.Status == p.TrangThai || m.Status == DriverChargeStatus.ChoDoiSoat) continue;

                p.TrangThai = m.Status;
                p.SessionId = m.Session?.Id;
                p.NgayXuLy = now;
                p.NguoiXuLyTen = "Tự động (đối soát Excel)";
                if (m.Session != null) nhan[m.Session.Id] = p.CustomerId;
                doi++;
                var tenTram = p.Station?.TenTram ?? "trạm";
                switch (m.Status)
                {
                    case DriverChargeStatus.CanChon:
                        ZaloNotify.Owners(db, tenantId, ZaloKinds.PhieuXemLai, ZaloText.DriverToReview(tenTram, p.GuiLuc, p.Kwh));
                        break;
                    case DriverChargeStatus.KhongThay:
                        ZaloNotify.Customer(db, tenantId, p.CustomerId, ZaloKinds.KhongTimThay, ZaloText.DriverNotFound(tenTram, p.GuiLuc, p.Kwh));
                        break;
                    case DriverChargeStatus.TuChoi:
                        p.GhiChu = "Bạn đã gửi ảnh cho lượt sạc này rồi.";
                        break;
                    case DriverChargeStatus.NhuongUngDung:
                        ZaloNotify.Customer(db, tenantId, p.CustomerId, ZaloKinds.TuChoi, ZaloText.DriverYielded(tenTram, p.GuiLuc));
                        break;
                }
            }
        }
        await db.SaveChangesAsync(ct);
        return doi;
    }

    /// <summary>Phiên của trạm quanh lúc gửi, hoặc quanh giờ cắm sạc trên ảnh lịch sử (đủ rộng để lọc tiếp bằng <see cref="DriverChargeRules.Candidates"/>).</summary>
    public static Task<List<DriverSession>> SessionsAsync(AppDbContext db, DriverCharge p, CancellationToken ct = default)
    {
        var tu = p.AnhBatDau is { } bd ? bd - DriverChargeRules.LechGioGoiY : p.GuiLuc - SessionDay.LuiLocBatDau;
        var den = p.AnhBatDau is { } bd2 ? bd2 + DriverChargeRules.LechGioGoiY : p.GuiLuc;
        return db.ChargingSessions.AsNoTracking()
            .Where(x => x.StationId == p.StationId && x.TenantId == p.TenantId && x.BatDau >= tu && x.BatDau <= den)
            .Select(x => new DriverSession(x.Id, x.MaPhien, x.BatDau, x.Dung, x.KetThuc, x.Kwh, x.ThieuKwh)).ToListAsync(ct);
    }

    /// <summary>Cộng điểm các phiếu đã rõ phiên và đã hết hạn chờ khách có ảnh ứng dụng. Dùng CSDL hệ thống.</summary>
    public static async Task<int> SettleAsync(SystemDbFactory dbf, DateTime now, ILogger log, CancellationToken ct = default)
    {
        List<long> ids;
        await using (var db = dbf.Create())
        {
            var moc = now.AddDays(-ClaimRules.HanGuiNgay);
            ids = await db.DriverCharges
                .Where(x => x.TrangThai == DriverChargeStatus.ChoCongDiem && (x.Session!.BatDau <= moc || x.AnhMaPhien == x.Session.MaPhien) && !x.Session.ThieuKwh
                    && x.Station!.Tenant!.DangHoatDong && x.Station.Tenant.EnableLoyalty)
                .OrderBy(x => x.Id).Select(x => x.Id).ToListAsync(ct);
        }
        var n = 0;
        foreach (var id in ids)
        {
            // Mỗi phiếu một giao dịch: một phiếu lỗi (VD khách vừa gửi ảnh ứng dụng cùng lúc) không cản phiếu khác, lượt sau xét lại.
            try
            {
                await using var db = dbf.Create();
                if (await SettleOneAsync(db, id, now, ct)) n++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning(ex, "Chưa cộng được điểm phiếu ảnh trụ {Id}", id);
            }
        }
        return n;
    }

    private static async Task<bool> SettleOneAsync(AppDbContext db, long id, DateTime now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var p = await db.DriverCharges.Include(x => x.Session).Include(x => x.Customer).Include(x => x.Station)
            .FirstAsync(x => x.Id == id, ct);
        var s = p.Session;
        if (p.TrangThai != DriverChargeStatus.ChoCongDiem || s == null || now < DriverChargeRules.CongDiemTu(p, s.MaPhien, s.BatDau)) return false;

        p.NgayXuLy = now;
        var phone = p.Customer!.SoDienThoai;
        var tenTram = p.Station!.TenTram;
        if (await db.PointClaims.AnyAsync(c => c.MaPhien == s.MaPhien, ct))
        {
            p.TrangThai = DriverChargeStatus.NhuongUngDung;
            p.SessionId = null;
            ZaloNotify.Customer(db, p.TenantId, p.CustomerId, ZaloKinds.TuChoi, ZaloText.DriverYielded(tenTram, p.GuiLuc));
        }
        else if (!p.Customer.DangHoatDong || !await FleetLookup.ScreenPhotoDrivers(db).AnyAsync(d => d.TenantId == p.TenantId && d.SoDienThoai == phone, ct))
        {
            p.TrangThai = DriverChargeStatus.TuChoi;
            p.SessionId = null;
            p.GhiChu = "Số điện thoại không còn trong danh sách tài xế của trạm.";
            ZaloNotify.Customer(db, p.TenantId, p.CustomerId, ZaloKinds.TuChoi, ZaloText.DriverRejected(tenTram, p.GuiLuc, p.GhiChu));
        }
        else
        {
            var rules = await db.PointRateRules.AsNoTracking().Where(r => r.TenantId == p.TenantId && r.DangBat).ToListAsync(ct);
            var heSo = await FleetLookup.MultiplierAsync(db, p.TenantId, phone, ct);
            var diem = PointRules.Calculate(s.Kwh, s.BatDau, s.KetThuc, rules, s.StationId, heSo, s.Model);
            var claim = new PointClaim
            {
                TenantId = p.TenantId, StationId = s.StationId, CustomerId = p.CustomerId, MaPhien = s.MaPhien, SessionId = s.Id,
                AnhPath = p.AnhPath, AnhSha256 = p.AnhSha256, AnhKwh = p.Kwh, AnhBatDau = p.AnhBatDau,
                BatDauTheoMa = SessionIdDecoder.DecodeStartLocal(s.MaPhien) ?? s.BatDau,
                BienSo = await CustomerVehicles.CurrentAsync(db, p.CustomerId, ct),
                HeSoDiem = heSo, DiemDuKien = diem, DiemCong = diem, TrangThai = ClaimStatus.DaXacNhan,
                GhiChu = p.AnhBatDau != null ? "Tài xế xe dịch vụ gửi ảnh lịch sử sạc." : "Tài xế xe dịch vụ gửi ảnh màn hình trụ.", NgayGui = p.GuiLuc, NgayXuLy = now,
                NguoiXuLyId = p.NguoiXuLyId, NguoiXuLyTen = p.NguoiXuLyTen ?? "Tự động",
            };
            db.PointClaims.Add(claim);
            await db.SaveChangesAsync(ct);
            ClaimCredit.Add(db, claim, diem);
            p.TrangThai = DriverChargeStatus.DaCongDiem;
            p.DiemCong = diem;
            ZaloNotify.Customer(db, p.TenantId, p.CustomerId, ZaloKinds.CongDiem,
                ZaloText.Credited(diem, s.MaPhien, tenTram, ZaloText.Account(phone, p.Customer.HoTen, daXacMinh: true)));
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return p.TrangThai == DriverChargeStatus.DaCongDiem;
    }
}
