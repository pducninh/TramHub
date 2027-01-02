using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class PosShopForm
{
    public int? Id { get; set; }
    [Required(ErrorMessage = "Chọn trạm.")] public int? StationId { get; set; }
    [Required(ErrorMessage = "Nhập tên quán."), StringLength(120)] public string Ten { get; set; } = "";
    public PosShopKind Loai { get; set; } = PosShopKind.CaPhe;
    public bool LaCuaChuTram { get; set; }
    [StringLength(150)] public string? ChuQuan { get; set; }
    [StringLength(20)] public string? SoDienThoai { get; set; }

    /// <summary>"chung" = theo cấu hình chung · "khong" = không cộng điểm · "rieng" = <see cref="TichDiemMoiVnd"/>.</summary>
    public string CachTichDiem { get; set; } = "khong";
    [Range(1000, 10_000_000, ErrorMessage = "Mức tích điểm từ 1.000 đ.")] public int? TichDiemMoiVnd { get; set; }
    public bool NhanGoiMonTaiXe { get; set; } = true;
    /// <summary>Trả bằng điểm: null = không giới hạn · 0 = không nhận · số khác = tối đa % hóa đơn (một trong <see cref="MucTraDiem"/>).</summary>
    public int? TraDiem { get; set; }
    public static readonly int[] MucTraDiem = [10, 20, 30, 50, 70];
    public bool DangHoatDong { get; set; } = true;
}

public record PosShopStaffRow(PosShopStaff Link, ApplicationUser User);

public class QuanViewModel
{
    public List<PosShop> Shops { get; set; } = new();
    public Dictionary<int, List<PosShopStaffRow>> NhanVien { get; set; } = new();
    public int GiaTriMotDiemVnd { get; set; }
}

public class QuanFormViewModel
{
    public PosShopForm Form { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    public int TichDiemChung { get; set; }
}

/// <summary>
/// Quán tại trạm (café, quán ăn… — của chủ trạm hoặc của chủ khác) và tài khoản nhân viên quán. Chỉ chủ đầu tư.
/// Nhân viên quán (vai trò NhanVienQuan) chỉ bán hàng cho quán được gán, không thấy dữ liệu sạc / khách của trạm.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.Pos)]
public class QuanController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ITenantContext _tenant;
    private readonly AuditWriter _audit;

    public QuanController(AppDbContext db, UserManager<ApplicationUser> users, ITenantContext tenant, AuditWriter audit)
    {
        _db = db;
        _users = users;
        _tenant = tenant;
        _audit = audit;
    }

    private int TenantId => _tenant.TenantId!.Value;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var shops = await _db.PosShops.AsNoTracking().Include(s => s.Station)
            .OrderByDescending(s => s.DangHoatDong).ThenBy(s => s.Station!.TenTram).ThenBy(s => s.Ten).ToListAsync(ct);
        var links = await _db.PosShopStaffs.AsNoTracking().ToListAsync(ct);
        var uids = links.Select(l => l.UserId).Distinct().ToList();
        var users = await _users.Users.AsNoTracking().Where(u => uids.Contains(u.Id) && u.TenantId == TenantId).ToDictionaryAsync(u => u.Id, ct);
        return View(new QuanViewModel
        {
            Shops = shops,
            NhanVien = links.Where(l => users.ContainsKey(l.UserId)).GroupBy(l => l.ShopId)
                .ToDictionary(g => g.Key, g => g.Select(l => new PosShopStaffRow(l, users[l.UserId])).OrderByDescending(r => r.Link.LaQuanLy).ThenBy(r => r.User.HoTen).ToList()),
            GiaTriMotDiemVnd = await PointValue.CurrentAsync(_db, ct),
        });
    }

    [HttpGet]
    public async Task<IActionResult> Tao(CancellationToken ct) => View("Form", await FormVmAsync(new PosShopForm(), ct));

    [HttpGet]
    public async Task<IActionResult> Sua(int id, CancellationToken ct)
    {
        var s = await _db.PosShops.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s == null) return NotFound();
        return View("Form", await FormVmAsync(new PosShopForm
        {
            Id = s.Id, StationId = s.StationId, Ten = s.Ten, Loai = s.Loai, LaCuaChuTram = s.LaCuaChuTram, ChuQuan = s.ChuQuan, SoDienThoai = s.SoDienThoai,
            CachTichDiem = s.TichDiemMoiVnd switch { null => "chung", 0 => "khong", _ => "rieng" },
            TichDiemMoiVnd = s.TichDiemMoiVnd is > 0 ? s.TichDiemMoiVnd : null,
            NhanGoiMonTaiXe = s.NhanGoiMonTaiXe, DangHoatDong = s.DangHoatDong,
            TraDiem = !s.NhanTraBangDiem ? 0 : s.TraDiemToiDaPhanTram,
        }, ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu([Bind(Prefix = "Form")] PosShopForm f, CancellationToken ct)
    {
        if (f.StationId is int sid && !await _db.Stations.AnyAsync(s => s.Id == sid, ct)) ModelState.AddModelError("Form.StationId", "Trạm không hợp lệ.");
        if (!Enum.IsDefined(f.Loai)) f.Loai = PosShopKind.Khac;
        var phone = string.IsNullOrWhiteSpace(f.SoDienThoai) ? null : TextNormalizer.Phone(f.SoDienThoai);
        if (!string.IsNullOrWhiteSpace(f.SoDienThoai) && phone == null) ModelState.AddModelError("Form.SoDienThoai", "Số điện thoại chưa đúng (10 chữ số).");
        if (f.CachTichDiem != "rieng") ModelState.Remove("Form.TichDiemMoiVnd");
        else if (f.TichDiemMoiVnd == null) ModelState.AddModelError("Form.TichDiemMoiVnd", "Nhập số tiền để cộng 1 điểm.");
        if (!ModelState.IsValid) return View("Form", await FormVmAsync(f, ct));

        PosShop? s;
        if (f.Id is int id)
        {
            s = await _db.PosShops.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null) return NotFound();
        }
        else _db.PosShops.Add(s = new PosShop());
        s.StationId = f.StationId!.Value;
        s.Ten = f.Ten.Trim();
        s.Loai = f.Loai;
        // Chuyển từ quán của chủ trạm sang chủ khác: tiền thu trước lúc này vẫn là của chủ trạm.
        if (f.Id != null && s.LaCuaChuTram && !f.LaCuaChuTram) s.ChotCaTu = DateTime.Now;
        s.LaCuaChuTram = f.LaCuaChuTram;
        s.ChuQuan = string.IsNullOrWhiteSpace(f.ChuQuan) ? null : f.ChuQuan.Trim();
        s.SoDienThoai = phone;
        s.TichDiemMoiVnd = f.CachTichDiem switch { "chung" => null, "rieng" => f.TichDiemMoiVnd, _ => 0 };
        s.NhanGoiMonTaiXe = f.NhanGoiMonTaiXe;
        s.NhanTraBangDiem = f.TraDiem != 0;
        s.TraDiemToiDaPhanTram = f.TraDiem is int p && PosShopForm.MucTraDiem.Contains(p) ? p : null;
        s.DangHoatDong = f.DangHoatDong;
        _audit.Add(f.Id == null ? "Thêm quán tại trạm" : "Sửa quán tại trạm", $"{s.Ten} – {(s.LaCuaChuTram ? "của chủ trạm" : "chủ khác: " + (s.ChuQuan ?? "?"))}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = f.Id == null
            ? $"Đã thêm quán \"{s.Ten}\". Bước tiếp: cấp tài khoản cho nhân viên quán và thêm thực đơn."
            : $"Đã lưu quán \"{s.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Cấp tài khoản nhân viên quán (đăng nhập bằng SĐT). SĐT đã là nhân viên quán của chủ đầu tư này thì chỉ gán thêm quán.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThemNhanVien(int shopId, string? hoTen, string? soDienThoai, string? matKhau, bool laQuanLy, CancellationToken ct)
    {
        var shop = await _db.PosShops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shopId, ct);
        if (shop == null) return NotFound();
        var phone = TextNormalizer.Phone(soDienThoai);
        string? err = phone == null ? "Số điện thoại chưa đúng (10 chữ số, bắt đầu bằng 0)." : null;

        var user = phone == null ? null : await _users.FindByNameAsync(phone);
        if (err == null && user != null)
        {
            if (user.TenantId != TenantId || !await _users.IsInRoleAsync(user, Roles.NhanVienQuan))
                err = "Số điện thoại này đã có tài khoản khác trên hệ thống. Dùng số khác cho nhân viên quán.";
            else if (await _db.PosShopStaffs.AnyAsync(x => x.ShopId == shopId && x.UserId == user.Id, ct))
                err = "Người này đã là nhân viên của quán.";
        }
        else if (err == null)
        {
            if (string.IsNullOrWhiteSpace(hoTen)) err = "Nhập họ tên nhân viên.";
            else if (string.IsNullOrEmpty(matKhau) || matKhau.Length < 8) err = "Mật khẩu ít nhất 8 ký tự.";
        }
        if (err != null)
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index));
        }

        if (user == null)
        {
            user = new ApplicationUser { UserName = phone, PhoneNumber = phone, HoTen = hoTen!.Trim(), TenantId = TenantId };
            var r = await _users.CreateAsync(user, matKhau!);
            if (!r.Succeeded)
            {
                TempData["Error"] = string.Join(" ", r.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Index));
            }
            await _users.AddToRoleAsync(user, Roles.NhanVienQuan);
        }
        _db.PosShopStaffs.Add(new PosShopStaff { ShopId = shopId, UserId = user.Id, LaQuanLy = laQuanLy });
        _audit.Add("Thêm nhân viên quán", $"{user.HoTen} – {phone} – {shop.Ten}{(laQuanLy ? " (quản lý)" : "")}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã cấp tài khoản cho {user.HoTen}. Đăng nhập bằng SĐT {phone} — chỉ thấy màn hình bán hàng của {shop.Ten}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> QuanLy(int id, CancellationToken ct)
    {
        var l = await _db.PosShopStaffs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l == null) return NotFound();
        l.LaQuanLy = !l.LaQuanLy;
        _audit.Add(l.LaQuanLy ? "Cho quyền quản lý quán" : "Bỏ quyền quản lý quán", $"liên kết #{l.Id}");
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Gỡ nhân viên khỏi quán; không còn quán nào thì khóa tài khoản (đăng xuất ngay).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GoNhanVien(int id, CancellationToken ct)
    {
        var l = await _db.PosShopStaffs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l == null) return NotFound();
        _db.PosShopStaffs.Remove(l);
        var user = await _users.FindByIdAsync(l.UserId);
        _audit.Add("Gỡ nhân viên quán", $"{user?.HoTen} – {user?.UserName}");
        await _db.SaveChangesAsync(ct);
        if (user != null && user.TenantId == TenantId && !await _db.PosShopStaffs.AnyAsync(x => x.UserId == user.Id, ct))
        {
            user.DangHoatDong = false;
            await _users.UpdateAsync(user);
            await _users.UpdateSecurityStampAsync(user);
        }
        TempData["Success"] = "Đã gỡ nhân viên khỏi quán.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MatKhau(string userId, string? matKhau, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user == null || user.TenantId != TenantId || !await _users.IsInRoleAsync(user, Roles.NhanVienQuan)) return NotFound();
        if (string.IsNullOrEmpty(matKhau) || matKhau.Length < 8)
        {
            TempData["Error"] = "Mật khẩu ít nhất 8 ký tự.";
            return RedirectToAction(nameof(Index));
        }
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var r = await _users.ResetPasswordAsync(user, token, matKhau);
        if (r.Succeeded && !user.DangHoatDong)
        {
            user.DangHoatDong = true;
            await _users.UpdateAsync(user);
        }
        _audit.Add("Đặt lại mật khẩu nhân viên quán", $"{user.HoTen} – {user.UserName}");
        await _db.SaveChangesAsync(ct);
        TempData[r.Succeeded ? "Success" : "Error"] = r.Succeeded ? $"Đã đặt mật khẩu mới cho {user.HoTen}." : string.Join(" ", r.Errors.Select(e => e.Description));
        return RedirectToAction(nameof(Index));
    }

    private async Task<QuanFormViewModel> FormVmAsync(PosShopForm f, CancellationToken ct) => new()
    {
        Form = f,
        Trams = await _db.Stations.AsNoTracking().OrderBy(s => s.TenTram).ToListAsync(ct),
        TichDiemChung = (await TramHub.Infrastructure.Pos.PosService.SettingAsync(_db, TenantId, ct)).TichDiemMoiVnd,
    };
}
