using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using TramHub.Web.Controllers;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Ảnh sạc của tài xế xe dịch vụ (lịch sử sạc không có mã, màn hình trụ): nhân viên chọn đúng phiên trong Excel hoặc từ chối.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.Loyalty)]
public class PhieuTaiXeController(AppDbContext db, StationScope scope, AuditWriter audit, ITenantContext tenant, StorageOptions storage) : Controller
{
    private const int PageSize = 20;

    public async Task<IActionResult> Index(DriverChargeStatus? trangThai, bool tatCa = false, int trang = 1, CancellationToken ct = default)
    {
        if (trangThai == null && !tatCa) trangThai = DriverChargeStatus.CanChon;
        var q = await ScopedAsync();
        var vm = new PhieuTaiXeViewModel
        {
            TrangThai = trangThai,
            Dem = await q.GroupBy(x => x.TrangThai).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct),
        };
        if (trangThai is { } t) q = q.Where(x => x.TrangThai == t);
        vm.SoTrang = Math.Max(1, (int)Math.Ceiling(await q.CountAsync(ct) / (double)PageSize));
        vm.Trang = Math.Clamp(trang, 1, vm.SoTrang);
        vm.Items = await q.AsNoTracking().Include(x => x.Customer).Include(x => x.Station).Include(x => x.Session)
            .OrderByDescending(x => x.GuiLuc).Skip((vm.Trang - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        foreach (var p in vm.Items.Where(x => x.TrangThai is DriverChargeStatus.CanChon or DriverChargeStatus.KhongThay))
            vm.GoiY[p.Id] = (await FreeSessionsAsync(p, ct)).Take(5).ToList();
        if (await db.FleetCompanies.AnyAsync(c => c.DangHoatDong && c.ChoGuiAnhTru, ct))
            vm.TramIn = (await scope.StationsAsync()).Where(s => s.DangHoatDong).ToList();
        return View(vm);
    }

    /// <summary>Hướng dẫn cho nhân viên trạm (2 trang A4, xem được trên điện thoại). Đổi luồng / quyền thì sửa cùng bản cho tài xế.</summary>
    public IActionResult HuongDan() => View();

    public async Task<IActionResult> Anh(long id, CancellationToken ct)
    {
        var path = await (await ScopedAsync()).Where(x => x.Id == id).Select(x => x.AnhPath).FirstOrDefaultAsync(ct);
        return ReceiptFile.Serve(this, storage, path);
    }

    /// <summary>Nhận đúng phiên: chưa cộng điểm ngay, vẫn chờ hết 7 ngày để ưu tiên khách có ảnh ứng dụng.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Chon(long id, long sessionId, CancellationToken ct)
    {
        var p = await (await ScopedAsync()).Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        var s = (await FreeSessionsAsync(p, ct)).FirstOrDefault(x => x.Id == sessionId);
        if (p.TrangThai is not (DriverChargeStatus.CanChon or DriverChargeStatus.KhongThay) || s == null)
        {
            TempData["Error"] = "Phiếu đã được xử lý hoặc phiên này vừa có người khác nhận. Vui lòng xem lại.";
            return RedirectToAction(nameof(Index));
        }
        p.SessionId = s.Id;
        p.TrangThai = DriverChargeStatus.ChoCongDiem;
        Handled(p);
        audit.Add("Chọn phiên cho phiếu tài xế", $"{s.MaPhien} ({s.Kwh:0.##} kWh) cho {p.Customer?.SoDienThoai}, ảnh {p.Kwh:0.##} kWh");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Phiên này vừa được nhận cho phiếu khác. Vui lòng chọn lại.";
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = $"Đã nhận phiên. Điểm tự cộng từ {DriverChargeRules.CongDiemTu(p, s.MaPhien, s.BatDau):dd/MM/yyyy}.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Máy chưa đọc được ảnh lịch sử sạc: nhân viên nhập giờ cắm và số kWh trên ảnh để tìm đúng lượt (ảnh có thể gửi sau vài ngày).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NhapGio(long id, DateTime? gioCam, string? kwh, CancellationToken ct)
    {
        var p = await (await ScopedAsync()).Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        var so = ChargerScreenPrompt.ParseKwh(kwh);
        if (!DriverChargeRules.NhapGioDuoc(p) || gioCam is not { } gio || gio > p.GuiLuc || gio < p.GuiLuc.AddDays(-ClaimRules.HanGuiNgay)
            || so is not (> 0 and <= DriverChargeRules.KwhToiDa))
        {
            TempData["Error"] = $"Chưa lưu được. Giờ cắm phải trong {ClaimRules.HanGuiNgay} ngày trước lúc gửi ảnh, số kWh ghi như trên ảnh.";
            return RedirectToAction(nameof(Index), new { trangThai = p.TrangThai });
        }
        p.AnhBatDau = gio;
        p.Kwh = Math.Round(so.Value, 3);
        audit.Add("Nhập giờ sạc cho phiếu tài xế", $"{p.Customer?.SoDienThoai}: cắm {gio:HH:mm dd/MM/yyyy}, {p.Kwh:0.##} kWh");
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã tìm lại theo giờ trên ảnh. Chọn lượt sạc đúng bên dưới.";
        return RedirectToAction(nameof(Index), new { trangThai = p.TrangThai });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TuChoi(long id, string? lyDo, CancellationToken ct)
    {
        var p = await (await ScopedAsync()).Include(x => x.Customer).Include(x => x.Station).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        lyDo = lyDo?.Trim();
        if (string.IsNullOrEmpty(lyDo) || !DriverChargeRules.IsOpen(p.TrangThai))
        {
            TempData["Error"] = string.IsNullOrEmpty(lyDo) ? "Vui lòng ghi lý do từ chối (tài xế sẽ thấy)." : "Phiếu đã được xử lý trước đó.";
            return RedirectToAction(nameof(Index));
        }
        p.GhiChu = lyDo.Length > 300 ? lyDo[..300] : lyDo;
        p.TrangThai = DriverChargeStatus.TuChoi;
        p.SessionId = null;
        Handled(p);
        ZaloNotify.Customer(db, p.TenantId, p.CustomerId, ZaloKinds.TuChoi, ZaloText.DriverRejected(p.Station?.TenTram ?? "trạm", p.GuiLuc, p.GhiChu));
        audit.Add("Từ chối phiếu tài xế", $"{p.Customer?.SoDienThoai}, {p.GuiLuc:dd/MM/yyyy HH:mm}: {p.GhiChu}");
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã từ chối phiếu.";
        return RedirectToAction(nameof(Index));
    }

    private void Handled(DriverCharge p)
    {
        p.NgayXuLy = DateTime.Now;
        p.NguoiXuLyId = tenant.UserId;
        p.NguoiXuLyTen = tenant.UserName;
    }

    private async Task<IQueryable<DriverCharge>> ScopedAsync()
    {
        var allowed = await scope.AllowedStationIdsAsync();
        return allowed == null ? db.DriverCharges : db.DriverCharges.Where(x => allowed.Contains(x.StationId));
    }

    /// <summary>Phiên quanh lúc gửi, đủ kWh, chưa ai tích điểm và chưa tài xế khác nhận.</summary>
    private async Task<List<DriverSession>> FreeSessionsAsync(DriverCharge p, CancellationToken ct)
    {
        var list = DriverChargeRules.Candidates(p.GuiLuc, p.Kwh, await DriverChargeReconciler.SessionsAsync(db, p, ct), p.AnhBatDau).Where(x => !x.ThieuKwh).ToList();
        var ma = list.Select(x => x.MaPhien).ToList();
        var ids = list.Select(x => x.Id).ToList();
        var daTich = await db.PointClaims.Where(c => ma.Contains(c.MaPhien)).Select(c => c.MaPhien).ToListAsync(ct);
        var daNhan = await db.DriverCharges.Where(c => c.Id != p.Id && c.SessionId != null && ids.Contains(c.SessionId.Value)).Select(c => c.SessionId!.Value).ToListAsync(ct);
        return list.Where(x => !daTich.Contains(x.MaPhien) && !daNhan.Contains(x.Id)).ToList();
    }
}
