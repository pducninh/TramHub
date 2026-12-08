using EVStation.Core.Claims;
using EVStation.Core.Entities;
using EVStation.Core.Points;
using EVStation.Core.Wallet;
using EVStation.Infrastructure.Wallet;
using EVStation.Core.Sessions;
using EVStation.Core.Text;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Zalo;
using EVStation.Core.Zalo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EVStation.Infrastructure.Services;

public sealed record ClaimSubmission
{
    public required string Phone { get; init; }
    public string? HoTen { get; init; }
    public string? BienSo { get; init; }
    public required ReceiptData Receipt { get; init; }
    public bool KhachSuaTay { get; init; }
    public int? StationIdFromLink { get; init; }

    /// <summary>Chỉ nhận trạm của chủ đầu tư này (phiếu gửi qua Zalo OA riêng của chủ đầu tư).</summary>
    public int? TenantScope { get; init; }
    public required string TempImagePath { get; init; }
    public required string ImageSha256 { get; init; }
    public string? AiJson { get; init; }
    public string? AiProvider { get; init; }
    public string? AiModel { get; init; }
}

public sealed class ClaimResult
{
    public required ClaimDecision Decision { get; init; }
    public PointClaim? Claim { get; init; }
    public Customer? Customer { get; init; }
    public bool KhachMoi { get; init; }
    public string? TenTram { get; init; }
    public string? TenChuDauTu { get; init; }
    public int SoDuVi { get; init; }
}

/// <summary>Ghi điểm vào sổ cái — nơi DUY NHẤT tạo bút toán cộng điểm từ phiếu.</summary>
public static class PointBook
{
    public static PointLedger Credit(AppDbContext db, PointClaim claim, int points, string? userId = null, string? userName = null)
    {
        var entry = new PointLedger
        {
            TenantId = claim.TenantId,
            CustomerId = claim.CustomerId,
            Loai = LedgerType.Cong,
            SoDiem = points,
            SourceModule = SourceModule.Loyalty,
            ReferenceId = claim.MaPhien, // mã phiên duy nhất toàn nền tảng
            ClaimId = claim.Id == 0 ? null : claim.Id,
            HetHanLuc = DateTime.Now.AddMonths(PointRules.HanDiemThang),
            GhiChu = $"Phiên sạc {claim.MaPhien}",
            NguoiTaoId = userId,
            NguoiTaoTen = userName ?? "Hệ thống",
        };
        db.PointLedgers.Add(entry);
        return entry;
    }

    /// <summary>Điểm KHẢ DỤNG của ví (đã trừ điểm đang tạm giữ) — xem <see cref="WalletLedger.AvailableAsync"/>.</summary>
    public static Task<int> BalanceAsync(AppDbContext db, int customerId, int tenantId, CancellationToken ct = default) =>
        WalletLedger.AvailableAsync(db, customerId, tenantId, DateTime.Now, ct);
}

/// <summary>Khách gửi ảnh phiếu sạc (không cần đăng nhập).</summary>
public sealed class ClaimService
{
    private readonly SystemDbFactory _dbf;
    private readonly StorageOptions _storage;
    private readonly ILogger<ClaimService> _log;

    public ClaimService(SystemDbFactory dbf, StorageOptions storage, ILogger<ClaimService> log)
    {
        _dbf = dbf;
        _storage = storage;
        _log = log;
    }

    public async Task<Customer?> FindCustomerAsync(string phone)
    {
        await using var db = _dbf.Create();
        return await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.SoDienThoai == phone);
    }

    /// <summary>Phiên đã có người gửi chưa — báo sớm cho khách đỡ mất công.</summary>
    public async Task<bool> IsClaimedAsync(string? maPhien)
    {
        var id = SessionIdDecoder.Normalize(maPhien);
        if (id == null) return false;
        await using var db = _dbf.Create();
        return await db.PointClaims.AnyAsync(c => c.MaPhien == id);
    }

    public async Task<StationCandidate?> GetStationAsync(int id)
    {
        await using var db = _dbf.Create();
        return await db.Stations.AsNoTracking().Where(s => s.Id == id && s.DangHoatDong)
            .Select(s => new StationCandidate(s.Id, s.TenantId, s.TenTram, s.DiaChi, s.TenNhanDien, s.DonGiaKwh))
            .FirstOrDefaultAsync();
    }

    public async Task<ClaimResult> SubmitAsync(ClaimSubmission s, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = DateTime.Now;
        var r = s.Receipt;
        var id = SessionIdDecoder.Normalize(r.MaPhien);

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.SoDienThoai == s.Phone, ct);

        // 1. Xác định trạm
        StationCandidate? station = null;
        string? stationProblem = null;
        var extraFlags = new List<string>();
        var all = await db.Stations.AsNoTracking().Where(x => x.DangHoatDong && (s.TenantScope == null || x.TenantId == s.TenantScope))
            .Select(x => new StationCandidate(x.Id, x.TenantId, x.TenTram, x.DiaChi, x.TenNhanDien, x.DonGiaKwh))
            .ToListAsync(ct);
        if (s.StationIdFromLink is int linkId)
        {
            var linked = all.FirstOrDefault(x => x.Id == linkId);
            if (linked == null) stationProblem = "Trạm không còn tham gia chương trình tích điểm.";
            else if (string.IsNullOrWhiteSpace(r.DiaChi))
            {
                station = linked;
                extraFlags.Add("Không đọc được địa chỉ trạm trên ảnh.");
            }
            else if (StationMatcher.Matches(r.DiaChi, linked)) station = linked;
            else stationProblem = $"Địa chỉ trên ảnh không phải trạm {linked.TenTram}.";
        }
        else
        {
            var matches = StationMatcher.Match(r.DiaChi, all);
            if (matches.Count == 1) station = matches[0];
            else if (matches.Count > 1) stationProblem = "Không xác định được trạm. Vui lòng quét mã QR dán tại trạm để gửi phiếu.";
        }

        // 2. Tra cứu chống gian lận
        var claimed = id != null && await db.PointClaims.AnyAsync(c => c.MaPhien == id, ct);
        var dupImage = await db.PointClaims.AnyAsync(c => c.AnhSha256 == s.ImageSha256, ct);

        SessionFacts? session = null;
        if (id != null && station != null)
            session = await db.ChargingSessions.AsNoTracking()
                .Where(x => x.MaPhien == id && x.StationId == station.Id)
                .Select(x => new SessionFacts(x.Id, x.BatDau, x.Kwh))
                .FirstOrDefaultAsync(ct);

        var todayCount = 0;
        var overlap = false;
        if (customer != null)
        {
            var today = now.Date;
            todayCount = await db.PointClaims.CountAsync(c => c.CustomerId == customer.Id && c.NgayGui >= today, ct);
            if (id != null)
            {
                var start = SessionIdDecoder.DecodeStartLocal(id)!.Value;
                var from = start.AddMinutes(-10);
                var to = start.AddMinutes(10);
                overlap = await db.PointClaims.AnyAsync(c => c.CustomerId == customer.Id && c.BatDauTheoMa > from && c.BatDauTheoMa < to, ct);
            }
        }

        var decision = ClaimRules.Evaluate(new ClaimInput
        {
            Receipt = r,
            Now = now,
            KhachSuaTay = s.KhachSuaTay,
            Station = station,
            StationProblem = stationProblem,
            MaPhienDaTichDiem = claimed,
            AnhDaGui = dupImage,
            Session = session,
            SoPhieuCuaKhachHomNay = todayCount,
            TrungGioPhieuKhac = overlap,
        });
        if (!decision.BiTuChoi && extraFlags.Count > 0)
        {
            decision.CanXemLai.AddRange(extraFlags);
            decision.Status = ClaimStatus.CanXemLai;
            decision.DiemCong = null;
        }

        if (decision.BiTuChoi)
        {
            TryDelete(s.TempImagePath);
            return new ClaimResult { Decision = decision, Customer = customer };
        }

        // 3. Lưu phiếu (+ cộng điểm nếu đã khớp Excel)
        var isNew = customer == null;
        if (customer == null)
        {
            customer = new Customer { SoDienThoai = s.Phone, HoTen = Clean(s.HoTen), BienSo = Clean(s.BienSo)?.ToUpperInvariant() };
            db.Customers.Add(customer);
        }
        else
        {
            customer.HoTen ??= Clean(s.HoTen);
            customer.BienSo ??= Clean(s.BienSo)?.ToUpperInvariant();
        }

        var ext = Path.GetExtension(s.TempImagePath).ToLowerInvariant();
        var rel = Path.Combine("receipts", station!.TenantId.ToString(), now.ToString("yyyyMM"), $"{id}{ext}");
        var claim = new PointClaim
        {
            TenantId = station.TenantId,
            StationId = station.Id,
            Customer = customer,
            MaPhien = id!,
            AnhPath = rel,
            AnhSha256 = s.ImageSha256,
            AiNhaCungCap = s.AiProvider,
            AiModel = s.AiModel,
            AiJson = s.AiJson,
            AnhBatDau = r.BatDau,
            AnhKetThuc = r.KetThuc,
            AnhKwh = r.Kwh,
            AnhTongTien = r.TongTien,
            AnhDiaChi = r.DiaChi,
            KhachSuaTay = s.KhachSuaTay,
            BatDauTheoMa = decision.BatDauTheoMa!.Value,
            TrangThai = decision.Status,
            GhiChu = decision.GhiChu,
            SessionId = session?.Id,
            DiemDuKien = decision.DiemDuKien,
            DiemCong = decision.DiemCong,
            NgayXuLy = decision.Status == ClaimStatus.DaXacNhan ? now : null,
            NguoiXuLyTen = decision.Status == ClaimStatus.DaXacNhan ? "Tự động" : null,
        };
        db.PointClaims.Add(claim);
        if (decision.Status == ClaimStatus.CanXemLai)
            ZaloNotify.Owners(db, station.TenantId, ZaloKinds.PhieuXemLai, ZaloText.ToReview(id!, station.TenTram, decision.CanXemLai.FirstOrDefault()));

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            if (decision.Status == ClaimStatus.DaXacNhan)
            {
                PointBook.Credit(db, claim, decision.DiemCong!.Value);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            _log.LogWarning(ex, "Không lưu được phiếu {MaPhien}", id);
            TryDelete(s.TempImagePath);
            var dup = new ClaimDecision { Status = ClaimStatus.TuChoi, MaPhien = id };
            dup.LyDoTuChoi.Add("Phiên sạc này vừa được gửi tích điểm.");
            return new ClaimResult { Decision = dup };
        }

        MoveImage(s.TempImagePath, rel);

        var tenantName = await db.Tenants.Where(t => t.Id == station.TenantId).Select(t => t.Ten).FirstAsync(ct);
        return new ClaimResult
        {
            Decision = decision,
            Claim = claim,
            Customer = customer,
            KhachMoi = isNew,
            TenTram = station.TenTram,
            TenChuDauTu = tenantName,
            SoDuVi = await PointBook.BalanceAsync(db, customer.Id, station.TenantId, ct),
        };
    }

    private void MoveImage(string temp, string rel)
    {
        try
        {
            var dest = _storage.Resolve(rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Move(temp, dest, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Không chuyển được ảnh phiếu {Rel}", rel);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* bỏ qua */ }
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed class ReconcileSummary
{
    public int XacNhan { get; set; }
    public int DiemCong { get; set; }
    public int CanXemLai { get; set; }
    public int KhongTimThay { get; set; }
}

/// <summary>
/// Đối soát phiếu với dữ liệu Excel (chạy ngay sau mỗi lần nhập file, trong ngữ cảnh chủ đầu tư).
/// </summary>
public static class ClaimReconciler
{
    public static async Task<ReconcileSummary> ReconcileAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var summary = new ReconcileSummary();
        var pending = await db.PointClaims
            .Where(c => c.TenantId == tenantId && c.SessionId == null &&
                        (c.TrangThai == ClaimStatus.ChoDoiSoat || c.TrangThai == ClaimStatus.CanXemLai || c.TrangThai == ClaimStatus.KhongTimThay))
            .ToListAsync(ct);
        if (pending.Count == 0) return summary;

        var ids = pending.Select(c => c.MaPhien).ToList();
        var sessions = new List<ChargingSession>();
        foreach (var chunk in ids.Chunk(500))
            sessions.AddRange(await db.ChargingSessions.Where(s => s.TenantId == tenantId && chunk.Contains(s.MaPhien)).ToListAsync(ct));
        var byId = sessions.ToDictionary(s => s.MaPhien);

        var stationIds = pending.Select(c => c.StationId).Distinct().ToList();
        var latestByStation = await db.ChargingSessions.Where(s => stationIds.Contains(s.StationId))
            .GroupBy(s => s.StationId).Select(g => new { g.Key, Max = g.Max(x => x.BatDau) })
            .ToDictionaryAsync(x => x.Key, x => x.Max, ct);

        var stationNames = await db.Stations.Where(x => stationIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.TenTram, ct);
        string Name(int id) => stationNames.GetValueOrDefault(id, "trạm");

        var now = DateTime.Now;
        foreach (var c in pending)
        {
            if (byId.TryGetValue(c.MaPhien, out var s) && s.StationId == c.StationId)
            {
                c.SessionId = s.Id;
                var issues = ClaimRules.CompareWithSession(c.AnhKwh, c.AnhBatDau, new SessionFacts(s.Id, s.BatDau, s.Kwh));
                if (c.TrangThai != ClaimStatus.CanXemLai && issues.Count == 0)
                {
                    c.TrangThai = ClaimStatus.DaXacNhan;
                    c.DiemCong = PointRules.FromKwh(s.Kwh);
                    c.NgayXuLy = now;
                    c.NguoiXuLyTen = "Tự động (đối soát Excel)";
                    PointBook.Credit(db, c, c.DiemCong.Value);
                    ZaloNotify.Customer(db, c.TenantId, c.CustomerId, ZaloKinds.CongDiem, ZaloText.Credited(c.DiemCong.Value, c.MaPhien, Name(c.StationId)));
                    summary.XacNhan++;
                    summary.DiemCong += c.DiemCong.Value;
                }
                else
                {
                    if (c.TrangThai != ClaimStatus.CanXemLai)
                        ZaloNotify.Owners(db, c.TenantId, ZaloKinds.PhieuXemLai, ZaloText.ToReview(c.MaPhien, Name(c.StationId), issues.FirstOrDefault()));
                    if (issues.Count > 0) c.GhiChu = string.Join('\n', new[] { c.GhiChu }.Concat(issues).Where(x => !string.IsNullOrEmpty(x)));
                    c.TrangThai = ClaimStatus.CanXemLai;
                    summary.CanXemLai++;
                }
            }
            else if (c.TrangThai == ClaimStatus.ChoDoiSoat
                     && latestByStation.TryGetValue(c.StationId, out var latest) && latest > c.BatDauTheoMa.AddDays(1))
            {
                // Excel đã có dữ liệu sau thời điểm phiên này hơn 1 ngày mà vẫn không thấy phiên.
                c.TrangThai = ClaimStatus.KhongTimThay;
                c.GhiChu = "Không tìm thấy phiên trong dữ liệu trạm đã nhập.";
                c.NgayXuLy = now;
                ZaloNotify.Customer(db, c.TenantId, c.CustomerId, ZaloKinds.KhongTimThay, ZaloText.NotFound(c.MaPhien, Name(c.StationId)));
                summary.KhongTimThay++;
            }
        }
        await db.SaveChangesAsync(ct);
        return summary;
    }
}
