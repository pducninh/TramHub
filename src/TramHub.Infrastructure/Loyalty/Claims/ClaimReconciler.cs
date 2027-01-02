using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Fleet;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Loyalty;

public sealed class ReconcileSummary
{
    public int XacNhan { get; set; }
    public int DiemCong { get; set; }
    public int CanXemLai { get; set; }
    public int KhongTimThay { get; set; }

    /// <summary>Phiếu nhận nhầm trạm đã được chuyển về đúng trạm theo Excel.</summary>
    public int ChuyenTram { get; set; }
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

        var stations = await db.Stations.Where(x => x.TenantId == tenantId)
            .Select(x => new StationCandidate(x.Id, x.TenantId, x.TenTram, x.DiaChi, x.TenNhanDien, x.DonGiaKwh))
            .ToListAsync(ct);
        var stationNames = stations.ToDictionary(x => x.Id, x => x.TenTram);
        string Name(int id) => stationNames.GetValueOrDefault(id, "trạm");

        // Tin Zalo ghi rõ khách nào được cộng điểm (hàng đợi chỉ gửi tới Zalo đã liên kết với chính khách đó).
        var customerIds = pending.Select(c => c.CustomerId).Distinct().ToList();
        var accounts = new Dictionary<int, string>();
        foreach (var chunk in customerIds.Chunk(500))
            foreach (var k in await db.Customers.Where(x => chunk.Contains(x.Id)).Select(x => new { x.Id, x.SoDienThoai, x.HoTen }).ToListAsync(ct))
                accounts[k.Id] = ZaloText.Account(k.SoDienThoai, k.HoTen, daXacMinh: true);
        string Account(int id) => accounts.GetValueOrDefault(id) ?? ZaloText.Account(null, null, daXacMinh: true);

        var rateRules = await db.PointRateRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.DangBat)
            .ToListAsync(ct);

        // Hệ số doanh nghiệp tính tại lúc cộng điểm (chủ trạm thêm tài xế sau khi khách gửi phiếu vẫn được hưởng).
        var heSoTheoKhach = await FleetLookup.MultipliersAsync(db, tenantId, customerIds, ct);

        var now = DateTime.Now;
        foreach (var c in pending)
        {
            if (byId.TryGetValue(c.MaPhien, out var s))
            {
                c.SessionId = s.Id;
                string? moveIssue = null;
                if (s.StationId != c.StationId)
                {
                    // Phiếu nhận nhầm trạm (trùng tên, khách chọn nhầm) → theo trạm của mã phiên trong Excel.
                    var note = $"Đã tự chuyển từ trạm {Name(c.StationId)} sang {Name(s.StationId)} theo mã phiên trong Excel.";
                    c.GhiChu = c.TrangThai == ClaimStatus.KhongTimThay || string.IsNullOrEmpty(c.GhiChu) ? note : c.GhiChu + "\n" + note;
                    c.StationId = s.StationId;
                    summary.ChuyenTram++;
                    if (StationMatcher.Conflicts(c.AnhDiaChi, s.StationId, stations))
                        moveIssue = $"Địa chỉ trên ảnh không khớp trạm {Name(s.StationId)} ghi trong Excel.";
                }
                var issues = ClaimRules.CompareWithSession(c.AnhKwh, c.AnhBatDau, new SessionFacts(s.Id, s.BatDau, s.Kwh, s.KetThuc, s.ThieuKwh));
                if (moveIssue != null) issues.Insert(0, moveIssue);
                if (c.TrangThai != ClaimStatus.CanXemLai && issues.Count == 0)
                {
                    c.TrangThai = ClaimStatus.DaXacNhan;
                    c.HeSoDiem = heSoTheoKhach.GetValueOrDefault(c.CustomerId, 1m);
                    c.DiemCong = PointRules.Calculate(s.Kwh, s.BatDau, s.KetThuc, rateRules, s.StationId, c.HeSoDiem, s.Model);
                    c.NgayXuLy = now;
                    c.NguoiXuLyTen = "Tự động (đối soát Excel)";
                    ClaimCredit.Add(db, c, c.DiemCong.Value);
                    ZaloNotify.Customer(db, c.TenantId, c.CustomerId, ZaloKinds.CongDiem, ZaloText.Credited(c.DiemCong.Value, c.MaPhien, Name(c.StationId), Account(c.CustomerId)));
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
                ZaloNotify.Customer(db, c.TenantId, c.CustomerId, ZaloKinds.KhongTimThay, ZaloText.NotFound(c.MaPhien, Name(c.StationId), Account(c.CustomerId)));
                summary.KhongTimThay++;
            }
        }
        await db.SaveChangesAsync(ct);
        return summary;
    }
}
