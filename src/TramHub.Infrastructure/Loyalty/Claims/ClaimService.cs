using TramHub.Core.Shared.Billing;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Fleet;
using TramHub.Infrastructure.Shared.Wallet;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.Loyalty;

public sealed record ClaimSubmission
{
    public required string Phone { get; init; }
    public string? HoTen { get; init; }
    public string? BienSo { get; init; }
    public required ReceiptData Receipt { get; init; }
    public bool KhachSuaTay { get; init; }
    public int? StationIdFromLink { get; init; }

    /// <summary>Trạm khách tự chọn khi nhiều trạm trùng tên trên ảnh (chỉ nhận nếu nằm trong danh sách trùng).</summary>
    public int? TramKhachChon { get; init; }

    /// <summary>Mã giới thiệu bạn bè (chỉ dùng khi tạo khách mới).</summary>
    public string? MaGioiThieu { get; init; }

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

/// <summary>Cộng điểm cho phiếu — nơi DUY NHẤT của Loyalty tạo bút toán cộng điểm phiên sạc (qua ví dùng chung).</summary>
public static class ClaimCredit
{
    /// <summary>ReferenceId = mã phiên (duy nhất toàn nền tảng) → CSDL chặn cộng điểm hai lần cho một phiên.</summary>
    public static PointLedger Add(AppDbContext db, PointClaim claim, int points, string? userId = null, string? userName = null)
    {
        TramHub.Infrastructure.Shared.Integrations.Webhooks.Enqueue(db, claim.TenantId, TramHub.Core.Shared.Integrations.WebhookEvents.CongDiem,
            new { maPhien = claim.MaPhien, tramId = claim.StationId, khachId = claim.CustomerId, soDiem = points });
        return WalletLedger.Add(db, claim.TenantId, claim.CustomerId, LedgerType.Cong, points, SourceModule.Loyalty, claim.MaPhien,
            $"Phiên sạc {claim.MaPhien}", userName, DateTime.Now, userId);
    }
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
        return await ActiveStations(db).Where(s => s.Id == id)
            .Select(s => new StationCandidate(s.Id, s.TenantId, s.TenTram, s.DiaChi, s.TenNhanDien, s.DonGiaKwh))
            .FirstOrDefaultAsync();
    }

    /// <summary>Tìm trạm của phiếu trước khi gửi (để hỏi khách khi nhiều trạm trùng tên).</summary>
    public async Task<StationResolution> ResolveStationAsync(ReceiptData r, int? linkId, int? tenantScope, int? tramKhachChon, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await ResolveStationAsync(db, r, linkId, tenantScope, tramKhachChon, ct);
    }

    /// <summary>
    /// Thứ tự: (1) mã phiên đã có trong Excel → trạm theo Excel; (2) QR tại trạm, đối chiếu tên trên ảnh;
    /// (3) tên trên ảnh; trùng nhiều trạm → khách chọn; (4) không nhận ra trạm nào → khách chọn, phiếu chuyển nhân viên xem lại.
    /// Trạm khách chọn chỉ có giá trị khi nằm trong danh sách đã đưa ra.
    /// </summary>
    private static async Task<StationResolution> ResolveStationAsync(AppDbContext db, ReceiptData r, int? linkId, int? tenantScope,
        int? tramKhachChon, CancellationToken ct)
    {
        var all = await ActiveStations(db).Where(x => tenantScope == null || x.TenantId == tenantScope)
            .OrderBy(x => x.TenTram).ThenBy(x => x.Id)
            .Select(x => new StationCandidate(x.Id, x.TenantId, x.TenTram, x.DiaChi, x.TenNhanDien, x.DonGiaKwh))
            .ToListAsync(ct);

        if (SessionIdDecoder.Normalize(r.MaPhien) is { } id)
        {
            var excelStationId = await db.ChargingSessions.AsNoTracking()
                .Where(x => x.MaPhien == id).Select(x => (int?)x.StationId).FirstOrDefaultAsync(ct);
            if (excelStationId is int sid)
            {
                var st = all.FirstOrDefault(x => x.Id == sid);
                if (st == null)
                    return new StationResolution { Problem = "Phiên sạc này thuộc trạm không còn tham gia hoặc không thuộc chương trình tích điểm này." };
                return new StationResolution
                {
                    Station = st,
                    CanXemLai = StationMatcher.Conflicts(r.DiaChi, sid, all)
                        ? $"Địa chỉ trên ảnh không khớp trạm {st.TenTram} ghi trong Excel." : null,
                };
            }
        }

        if (linkId is int lid)
        {
            var linked = all.FirstOrDefault(x => x.Id == lid);
            if (linked == null) return new StationResolution { Problem = "Trạm không còn tham gia chương trình tích điểm." };
            if (string.IsNullOrWhiteSpace(r.DiaChi))
                return new StationResolution { Station = linked, CanXemLai = "Không đọc được địa chỉ trạm trên ảnh." };
            if (StationMatcher.Matches(r.DiaChi, linked)) return new StationResolution { Station = linked };
            // Ảnh ghi rõ trạm khác → từ chối; không khớp trạm nào (có thể chủ trạm chưa khai đúng tên) → nhận, nhân viên xem lại.
            return StationMatcher.Match(r.DiaChi, all).Count > 0 || await OutsideScopeAsync(db, r, tenantScope, ct)
                ? new StationResolution { Problem = $"Địa chỉ trên ảnh không phải trạm {linked.TenTram}." }
                : new StationResolution { Station = linked, CanXemLai = StationResolution.LyDoKhongNhanRa(r.DiaChi) };
        }

        var matches = StationMatcher.Match(r.DiaChi, all);
        if (matches.Count == 1) return new StationResolution { Station = matches[0] };
        if (matches.Count == 0) return await UnrecognizedAsync(db, r, all, tenantScope, tramKhachChon, ct);
        if (matches.FirstOrDefault(x => x.Id == tramKhachChon) is { } chon) return new StationResolution { Station = chon };
        return new StationResolution { CanChon = matches, Problem = "Có nhiều trạm trùng tên. Vui lòng chọn đúng trạm bạn đã sạc." };
    }

    /// <summary>
    /// Không nhận ra trạm từ ảnh: KHÔNG từ chối ngay (thường do chủ trạm chưa khai đúng tên hoặc AI đọc sót) mà để khách chọn.
    /// Kênh chung nhiều chủ đầu tư chỉ liệt kê trạm công khai và khi danh sách đủ ngắn.
    /// </summary>
    private static async Task<StationResolution> UnrecognizedAsync(AppDbContext db, ReceiptData r, List<StationCandidate> all,
        int? tenantScope, int? tramKhachChon, CancellationToken ct)
    {
        if (await OutsideScopeAsync(db, r, tenantScope, ct))
            return new StationResolution { Problem = "Trạm trên ảnh không thuộc chương trình tích điểm này." };
        var lyDo = StationResolution.LyDoKhongNhanRa(r.DiaChi);
        var ds = all;
        if (tenantScope == null)
        {
            var congKhai = await ActiveStations(db).Where(x => x.HienThiCongKhai).Select(x => x.Id).ToListAsync(ct);
            ds = all.Where(x => congKhai.Contains(x.Id)).ToList();
            if (ds.Count > StationResolution.SoTramToiDaKenhChung) ds = [];
        }
        if (ds.Count == 0)
            return new StationResolution { Problem = lyDo + " Vui lòng quét mã QR tích điểm dán tại trạm để gửi lại, hoặc nhờ nhân viên trạm hỗ trợ." };
        if (ds.FirstOrDefault(x => x.Id == tramKhachChon) is { } chon)
            return new StationResolution { Station = chon, CanXemLai = $"{lyDo} Khách tự chọn trạm {chon.TenTram}." };
        return new StationResolution { CanChon = ds, KhongNhanRaTram = true, Problem = "Chưa nhận ra trạm trên ảnh. Vui lòng chọn trạm bạn đã sạc." };
    }

    /// <summary>Ảnh ghi rõ trạm của chủ đầu tư khác (ngoài phạm vi kênh đang gửi) → không phải "không nhận ra trạm".</summary>
    private static async Task<bool> OutsideScopeAsync(AppDbContext db, ReceiptData r, int? tenantScope, CancellationToken ct)
    {
        if (tenantScope == null || string.IsNullOrWhiteSpace(r.DiaChi)) return false;
        var khac = await ActiveStations(db).Where(x => x.TenantId != tenantScope)
            .Select(x => new StationCandidate(x.Id, x.TenantId, x.TenTram, x.DiaChi, x.TenNhanDien, x.DonGiaKwh))
            .ToListAsync(ct);
        return StationMatcher.Match(r.DiaChi, khac).Count > 0;
    }

    public async Task<ClaimResult> SubmitAsync(ClaimSubmission s, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = DateTime.Now;
        var r = s.Receipt;
        var id = SessionIdDecoder.Normalize(r.MaPhien);

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.SoDienThoai == s.Phone, ct);

        // 1. Xác định trạm
        var found = await ResolveStationAsync(db, r, s.StationIdFromLink, s.TenantScope, s.TramKhachChon, ct);
        var station = found.Station;
        var stationProblem = found.Problem;
        var extraFlags = new List<string>();
        if (found.CanXemLai != null) extraFlags.Add(found.CanXemLai);

        // 2. Tra cứu chống gian lận
        var claimed = id != null && await db.PointClaims.AnyAsync(c => c.MaPhien == id, ct);
        var dupImage = await db.PointClaims.AnyAsync(c => c.AnhSha256 == s.ImageSha256, ct);

        SessionFacts? session = null;
        if (id != null && station != null)
            session = await db.ChargingSessions.AsNoTracking()
                .Where(x => x.MaPhien == id && x.StationId == station.Id)
                .Select(x => new SessionFacts(x.Id, x.BatDau, x.Kwh, x.KetThuc, x.ThieuKwh, x.Model))
                .FirstOrDefaultAsync(ct);

        List<PointRateRule>? rateRules = null;
        if (station != null)
            rateRules = await db.PointRateRules.AsNoTracking()
                .Where(x => x.TenantId == station.TenantId && x.DangBat)
                .ToListAsync(ct);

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

        // Biển số: khách ghi trên phiếu; để trống thì dùng xe đang dùng của khách.
        // Hệ số điểm doanh nghiệp CHỈ theo SĐT tài xế chủ trạm đã đăng ký (không theo biển số khách tự khai).
        var plate = VehiclePlate.Normalize(s.BienSo);
        if (plate == null && customer != null)
            plate = await CustomerVehicles.CurrentAsync(db, customer.Id, ct);
        var heSo = station != null ? await FleetLookup.MultiplierAsync(db, station.TenantId, s.Phone, ct) : 1m;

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
            RateRules = rateRules,
            HeSoDiem = heSo,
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
            customer = new Customer { SoDienThoai = s.Phone, HoTen = Clean(s.HoTen) };
            customer.GioiThieuBoiId = await Referrals.FindReferrerAsync(db, s.MaGioiThieu, ct);
            db.Customers.Add(customer);
        }
        else
        {
            customer.HoTen ??= Clean(s.HoTen);
        }
        if (plate != null)
            await CustomerVehicles.UseAsync(db, customer, plate, now, boXeCuNhat: true, ct);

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
            BienSo = plate,
            HeSoDiem = heSo,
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
                ClaimCredit.Add(db, claim, decision.DiemCong!.Value);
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
            SoDuVi = await WalletLedger.AvailableAsync(db, customer.Id, station.TenantId, ct),
        };
    }

    /// <summary>
    /// Trạm còn nhận phiếu: trạm hoạt động, chủ đầu tư hoạt động, bật module tích điểm VÀ gói chưa tạm ngưng
    /// (gói quá hạn ở chế độ chỉ xem vẫn nhận phiếu để không ảnh hưởng uy tín trạm).
    /// </summary>
    internal static IQueryable<Station> ActiveStations(AppDbContext db)
    {
        var tamNgung = SubscriptionRules.TamNgungNeuHetHanTruoc(DateTime.Now);
        return db.Stations.AsNoTracking().Where(x => x.DangHoatDong && x.Tenant!.DangHoatDong && x.Tenant.EnableLoyalty
            && (x.Tenant.HetHan == null || x.Tenant.HetHan >= tamNgung || x.Tenant.TamKichHoatDen >= DateTime.Today));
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
