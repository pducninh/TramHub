using EVStation.Core.Entities;
using EVStation.Core.Tenancy;
using EVStation.Core.Text;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Services;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Areas.Manage.Controllers;

/// <summary>
/// Khách hàng của chủ đầu tư: chỉ thấy khách đã từng gửi phiếu / có điểm tại chủ đầu tư này.
/// Nhân viên kích hoạt tài khoản tại quầy (QR 10 phút); chủ đầu tư điều chỉnh điểm.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class KhachHangController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly ITenantContext _tenant;

    public KhachHangController(AppDbContext db, AuditWriter audit, ITenantContext tenant)
    {
        _db = db;
        _audit = audit;
        _tenant = tenant;
    }

    /// <summary>Khách có liên hệ với chủ đầu tư (lọc chủ đầu tư áp lên phiếu & sổ cái).</summary>
    private IQueryable<Customer> MyCustomers() =>
        _db.Customers.Where(c => _db.PointClaims.Any(p => p.CustomerId == c.Id) || _db.PointLedgers.Any(l => l.CustomerId == c.Id));

    public async Task<IActionResult> Index(string? tim, int trang = 1)
    {
        var q = MyCustomers().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(tim))
        {
            var k = tim.Trim();
            var digits = new string(k.Where(char.IsDigit).ToArray());
            q = digits.Length >= 3
                ? q.Where(c => c.SoDienThoai.Contains(digits) || (c.BienSo != null && c.BienSo.Contains(k)))
                : q.Where(c => (c.HoTen != null && c.HoTen.Contains(k)) || (c.BienSo != null && c.BienSo.Contains(k)));
        }
        var vm = new CustomerListViewModel { Tim = tim, TongSo = await q.CountAsync() };
        vm.SoTrang = Math.Max(1, (int)Math.Ceiling(vm.TongSo / (double)CustomerListViewModel.PageSize));
        vm.Trang = Math.Clamp(trang, 1, vm.SoTrang);
        var page = await q.OrderByDescending(c => _db.PointClaims.Where(p => p.CustomerId == c.Id).Max(p => (DateTime?)p.NgayGui))
            .Skip((vm.Trang - 1) * CustomerListViewModel.PageSize).Take(CustomerListViewModel.PageSize)
            .Select(c => new CustomerListItem
            {
                Customer = c,
                SoDu = _db.PointLedgers.Where(l => l.CustomerId == c.Id).Sum(l => (int?)l.SoDiem) ?? 0,
                SoPhieu = _db.PointClaims.Count(p => p.CustomerId == c.Id),
                PhieuCuoi = _db.PointClaims.Where(p => p.CustomerId == c.Id).Max(p => (DateTime?)p.NgayGui),
            })
            .ToListAsync();
        vm.Items = page;
        return View(vm);
    }

    public async Task<IActionResult> ChiTiet(int id) =>
        await DetailAsync(id) is { } vm ? View(vm) : NotFound();

    /// <summary>Cấp mã kích hoạt (cũng dùng để đặt lại mật khẩu khi khách quên).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KichHoat(int id)
    {
        var c = await MyCustomers().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (!c.DangHoatDong)
        {
            TempData["Error"] = "Tài khoản khách đang bị khóa.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var token = CustomerAccountService.IssueActivation(c);
        _audit.Add(c.DaKichHoat ? "Cấp lại mật khẩu khách" : "Kích hoạt tài khoản khách", c.SoDienThoai);
        await _db.SaveChangesAsync();

        var vm = (await DetailAsync(id))!;
        vm.LinkKichHoat = Url.Action("KichHoat", "Khach", new { area = "", t = token }, Request.Scheme);
        vm.QrKichHoat = QrImage.DataUri(vm.LinkKichHoat!, 6);
        vm.HetHanKichHoat = c.KichHoatHetHan;
        return View(nameof(ChiTiet), vm);
    }

    /// <summary>Chủ đầu tư cộng/trừ điểm thủ công (bắt buộc lý do, ghi sổ cái).</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> DieuChinh(int id, int soDiem, string? lyDo)
    {
        var c = await MyCustomers().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (soDiem == 0 || string.IsNullOrWhiteSpace(lyDo))
        {
            TempData["Error"] = "Nhập số điểm (khác 0, số âm để trừ) và lý do điều chỉnh.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var balance = await _db.PointLedgers.Where(l => l.CustomerId == id).SumAsync(l => l.SoDiem);
        if (balance + soDiem < 0)
        {
            TempData["Error"] = $"Khách chỉ còn {balance:N0} điểm, không trừ được {-soDiem:N0} điểm.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        _db.PointLedgers.Add(new PointLedger
        {
            CustomerId = id,
            Loai = LedgerType.DieuChinh,
            SoDiem = soDiem,
            HetHanLuc = soDiem > 0 ? DateTime.Now.AddMonths(Core.Points.PointRules.HanDiemThang) : null,
            GhiChu = "Điều chỉnh: " + lyDo.Trim(),
            NguoiTaoId = _tenant.UserId,
            NguoiTaoTen = _tenant.UserName,
        });
        _audit.Add("Điều chỉnh điểm khách", $"{c.SoDienThoai}: {soDiem:+#;-#} – {lyDo.Trim()}");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã {(soDiem > 0 ? "cộng" : "trừ")} {Math.Abs(soDiem):N0} điểm.";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    private async Task<CustomerDetailViewModel?> DetailAsync(int id)
    {
        var c = await MyCustomers().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return null;
        await RedemptionService.ExpireOverdueAsync(_db, id);
        var ledger = await _db.PointLedgers.AsNoTracking().Where(l => l.CustomerId == id).OrderByDescending(l => l.Id).Take(100).ToListAsync();
        return new CustomerDetailViewModel
        {
            Customer = c,
            SoDu = await _db.PointLedgers.Where(l => l.CustomerId == id).SumAsync(l => l.SoDiem),
            DiemCho = await _db.PointClaims.Where(p => p.CustomerId == id && (p.TrangThai == ClaimStatus.ChoDoiSoat || p.TrangThai == ClaimStatus.CanXemLai)).SumAsync(p => p.DiemDuKien),
            SoCai = ledger,
            Phieu = await _db.PointClaims.AsNoTracking().Include(p => p.Station).Where(p => p.CustomerId == id).OrderByDescending(p => p.NgayGui).Take(50).ToListAsync(),
            Ma = await _db.Redemptions.AsNoTracking().Where(r => r.CustomerId == id).OrderByDescending(r => r.NgayDoi).Take(50).ToListAsync(),
        };
    }
}
