using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Platform.Controllers;

public class AgentForm
{
    public int? Id { get; set; }
    [Required(ErrorMessage = "Nhập mã đại lý."), StringLength(20)] public string Ma { get; set; } = "";
    [Required(ErrorMessage = "Nhập tên đại lý."), StringLength(150)] public string Ten { get; set; } = "";
    [StringLength(15)] public string? SoDienThoai { get; set; }
    [StringLength(150), EmailAddress(ErrorMessage = "Email chưa đúng.")] public string? Email { get; set; }
    [StringLength(300)] public string? TaiKhoanNhan { get; set; }
    [Range(0, 50, ErrorMessage = "Tỷ lệ 0–50%.")] public decimal TyLeHoaHong { get; set; } = AgentRules.TyLeMacDinh;
    [Range(1, 60, ErrorMessage = "Thời hạn 1–60 tháng.")] public int SoThangHuong { get; set; } = AgentRules.ThangMacDinh;
    public bool DangHoatDong { get; set; } = true;
    [StringLength(500)] public string? GhiChu { get; set; }
}

public record AgentRow(Agent Agent, int SoChuDauTu, decimal ChuaTra, decimal DaTra);

public class DaiLyIndexViewModel
{
    public List<AgentRow> Items { get; set; } = new();
    public AgentForm Form { get; set; } = new();
}

public class DaiLyChiTietViewModel
{
    public Agent Agent { get; set; } = null!;
    public List<Tenant> ChuDauTu { get; set; } = new();
    public List<AgentCommission> HoaHong { get; set; } = new();
    public Dictionary<long, string> MaHoaDon { get; set; } = new();
    public Dictionary<int, string> TenChuDauTu { get; set; } = new();
    public List<Tenant> ChuaCoDaiLy { get; set; } = new();
    public string LinkDangKy { get; set; } = "";
}

/// <summary>Super Admin: chương trình đại lý — mã đại lý, gán chủ đầu tư, hoa hồng tự ghi khi hóa đơn trả đủ, đánh dấu đã trả.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class DaiLyController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;

    public DaiLyController(AppDbContext db, AuditWriter audit, SiteOptions site)
    {
        _db = db;
        _audit = audit;
        _site = site;
    }

    public async Task<IActionResult> Index(int? sua, CancellationToken ct)
    {
        var agents = await _db.Agents.AsNoTracking().OrderBy(a => a.Ten).ToListAsync(ct);
        var counts = await _db.Tenants.IgnoreQueryFilters().AsNoTracking().Where(t => t.DaiLyId != null)
            .GroupBy(t => t.DaiLyId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var money = await _db.AgentCommissions.AsNoTracking().Where(c => c.TrangThai != CommissionStatus.Huy)
            .GroupBy(c => new { c.AgentId, c.TrangThai }).Select(g => new { g.Key.AgentId, g.Key.TrangThai, Tien = g.Sum(c => c.SoTien) })
            .ToListAsync(ct);
        decimal Sum(int id, CommissionStatus s) => money.Where(m => m.AgentId == id && m.TrangThai == s).Sum(m => m.Tien);

        var vm = new DaiLyIndexViewModel
        {
            Items = agents.Select(a => new AgentRow(a, counts.GetValueOrDefault(a.Id), Sum(a.Id, CommissionStatus.ChuaTra), Sum(a.Id, CommissionStatus.DaTra))).ToList(),
        };
        if (sua != null && agents.FirstOrDefault(a => a.Id == sua) is { } x)
            vm.Form = new AgentForm
            {
                Id = x.Id, Ma = x.Ma, Ten = x.Ten, SoDienThoai = x.SoDienThoai, Email = x.Email, TaiKhoanNhan = x.TaiKhoanNhan,
                TyLeHoaHong = x.TyLeHoaHong, SoThangHuong = x.SoThangHuong, DangHoatDong = x.DangHoatDong, GhiChu = x.GhiChu,
            };
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu([Bind(Prefix = "Form")] AgentForm f, CancellationToken ct)
    {
        var ma = AgentRules.NormalizeCode(f.Ma);
        if (ma == null) ModelState.AddModelError("Form.Ma", "Mã 4–20 chữ cái / chữ số, không dấu.");
        else if (await _db.Agents.AnyAsync(a => a.Ma == ma && a.Id != f.Id, ct))
            ModelState.AddModelError("Form.Ma", "Mã này đã dùng cho đại lý khác.");
        else if (await _db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Slug == TextNormalizer.Slug(ma, 80), ct))
            ModelState.AddModelError("Form.Ma", "Mã trùng mã giới thiệu của một chủ đầu tư — chọn mã khác.");
        var phone = string.IsNullOrWhiteSpace(f.SoDienThoai) ? null : TextNormalizer.Phone(f.SoDienThoai);
        if (!string.IsNullOrWhiteSpace(f.SoDienThoai) && phone == null) ModelState.AddModelError("Form.SoDienThoai", "Số điện thoại chưa đúng.");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct());
            return RedirectToAction(nameof(Index), new { sua = f.Id });
        }

        Agent? a;
        if (f.Id is int id)
        {
            a = await _db.Agents.FindAsync([id], ct);
            if (a == null) return NotFound();
        }
        else
        {
            a = new Agent();
            _db.Agents.Add(a);
        }
        a.Ma = ma!;
        a.Ten = f.Ten.Trim();
        a.SoDienThoai = phone;
        a.Email = string.IsNullOrWhiteSpace(f.Email) ? null : f.Email.Trim();
        a.TaiKhoanNhan = string.IsNullOrWhiteSpace(f.TaiKhoanNhan) ? null : f.TaiKhoanNhan.Trim();
        a.TyLeHoaHong = Math.Round(f.TyLeHoaHong, 2);
        a.SoThangHuong = f.SoThangHuong;
        a.DangHoatDong = f.DangHoatDong;
        a.GhiChu = string.IsNullOrWhiteSpace(f.GhiChu) ? null : f.GhiChu.Trim();
        _audit.Add(f.Id == null ? "Thêm đại lý" : "Sửa đại lý", $"{a.Ma} – {a.Ten} – {a.TyLeHoaHong:0.##}% / {a.SoThangHuong} tháng");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu đại lý {a.Ten}.";
        return RedirectToAction(nameof(ChiTiet), new { id = a.Id });
    }

    public async Task<IActionResult> ChiTiet(int id, CancellationToken ct)
    {
        var a = await _db.Agents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a == null) return NotFound();
        var hh = await _db.AgentCommissions.AsNoTracking().Where(c => c.AgentId == id).OrderByDescending(c => c.Id).Take(300).ToListAsync(ct);
        var invIds = hh.Select(c => c.InvoiceId).ToList();
        var tenants = await _db.Tenants.IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        return View(new DaiLyChiTietViewModel
        {
            Agent = a,
            ChuDauTu = tenants.Where(t => t.DaiLyId == id).OrderBy(t => t.Ten).ToList(),
            ChuaCoDaiLy = tenants.Where(t => t.DaiLyId == null).OrderBy(t => t.Ten).ToList(),
            HoaHong = hh,
            MaHoaDon = await _db.Invoices.IgnoreQueryFilters().AsNoTracking().Where(i => invIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Ma ?? ("#" + i.Id), ct),
            TenChuDauTu = tenants.ToDictionary(t => t.Id, t => t.Ten),
            LinkDangKy = _site.Url("/dang-ky?gt=" + a.Ma),
        });
    }

    /// <summary>Gán chủ đầu tư có sẵn cho đại lý (hưởng hoa hồng từ hôm nay theo thời hạn của đại lý).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Gan(int id, int tenantId, CancellationToken ct)
    {
        var a = await _db.Agents.FindAsync([id], ct);
        var t = await _db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == tenantId, ct);
        if (a == null || t == null) return NotFound();
        if (t.DaiLyId != null) TempData["Error"] = "Chủ đầu tư này đã thuộc một đại lý.";
        else
        {
            t.DaiLyId = a.Id;
            t.DaiLyGanLuc = DateTime.Now;
            _audit.Add("Gán chủ đầu tư cho đại lý", $"{t.Ten} → {a.Ma}");
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = $"Đã gán {t.Ten} cho đại lý {a.Ten}.";
        }
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BoGan(int id, int tenantId, CancellationToken ct)
    {
        var t = await _db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == tenantId && x.DaiLyId == id, ct);
        if (t == null) return NotFound();
        t.DaiLyId = null;
        t.DaiLyGanLuc = null;
        _audit.Add("Bỏ gán chủ đầu tư khỏi đại lý", $"{t.Ten} (đại lý #{id})");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã bỏ gán {t.Ten}. Hoa hồng đã ghi trước đó giữ nguyên.";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    /// <summary>Đánh dấu đã chuyển tiền MỌI khoản hoa hồng chưa trả của đại lý (một lần chuyển khoản tổng).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DaTra(int id, string? ghiChu, CancellationToken ct)
    {
        var list = await _db.AgentCommissions.Where(c => c.AgentId == id && c.TrangThai == CommissionStatus.ChuaTra).ToListAsync(ct);
        if (list.Count == 0)
        {
            TempData["Error"] = "Không có khoản nào chưa trả.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var now = DateTime.Now;
        foreach (var c in list)
        {
            c.TrangThai = CommissionStatus.DaTra;
            c.TraLuc = now;
            c.NguoiTra = User.Identity?.Name;
            c.GhiChu = string.IsNullOrWhiteSpace(ghiChu) ? c.GhiChu : ghiChu.Trim();
        }
        var tong = list.Sum(c => c.SoTien);
        _audit.Add("Trả hoa hồng đại lý", $"Đại lý #{id}: {list.Count} khoản, {tong:N0} đ");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã ghi nhận trả {tong:N0} đ ({list.Count} khoản).";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Huy(long commissionId, string? lyDo, CancellationToken ct)
    {
        var c = await _db.AgentCommissions.FindAsync([commissionId], ct);
        if (c == null) return NotFound();
        if (c.TrangThai != CommissionStatus.ChuaTra) TempData["Error"] = "Chỉ hủy được khoản chưa trả.";
        else
        {
            c.TrangThai = CommissionStatus.Huy;
            c.GhiChu = string.IsNullOrWhiteSpace(lyDo) ? "Hủy" : lyDo.Trim();
            _audit.Add("Hủy hoa hồng đại lý", $"#{c.Id} {c.SoTien:N0} đ – {c.GhiChu}");
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = "Đã hủy khoản hoa hồng.";
        }
        return RedirectToAction(nameof(ChiTiet), new { id = c.AgentId });
    }
}
