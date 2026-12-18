using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Discovery;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Email;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Controllers;

/// <summary>Trang công khai cho chủ trạm: bảng giá, tự đăng ký dùng thử, điều khoản, quyền riêng tư.</summary>
[AllowAnonymous]
public class ChuTramController : Controller
{
    private readonly SystemDbFactory _dbf;
    private readonly TenantProvisioner _provisioner;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly EmailQueue _email;
    private readonly SiteOptions _site;
    private readonly ILogger<ChuTramController> _log;

    public ChuTramController(SystemDbFactory dbf, TenantProvisioner provisioner, SignInManager<ApplicationUser> signIn,
        EmailQueue email, SiteOptions site, ILogger<ChuTramController> log)
    {
        _dbf = dbf;
        _provisioner = provisioner;
        _signIn = signIn;
        _email = email;
        _site = site;
        _log = log;
    }

    [HttpGet("/bang-gia")]
    public async Task<IActionResult> BangGia(CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var s = await BillingService.SettingsAsync(db, ct);
        return View(new BangGiaViewModel
        {
            DungThu = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Ma == PlanCodes.DungThu, ct),
            Plans = await BillingService.PlansForSaleAsync(db, ct),
            Cycles = BillingRules.ParseCycles(s.KyThanhToan).ToList(),
            GiaRuaXeKhoangThang = s.GiaRuaXeKhoangThang,
            ThueSuatPhanTram = s.ThueSuatPhanTram,
            ChoPhepTuDangKy = s.ChoPhepTuDangKy,
        });
    }

    [HttpGet("/dang-ky")]
    public async Task<IActionResult> DangKy(string? gt, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated == true) return Redirect("/quan-ly");
        var vm = new DangKyViewModel { MaGioiThieu = gt };
        if (await PrepareAsync(vm, ct) is { } closed) return closed;
        return View(vm);
    }

    [HttpPost("/dang-ky"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> DangKy(DangKyViewModel vm, CancellationToken ct)
    {
        if (await PrepareAsync(vm, ct) is { } closed) return closed;
        // Ô bẫy: người thật không thấy ô này.
        if (!string.IsNullOrEmpty(vm.Website)) return Redirect("/");
        if (!vm.DongY) ModelState.AddModelError(nameof(vm.DongY), "Vui lòng đồng ý điều khoản để tiếp tục.");
        if (!string.IsNullOrWhiteSpace(vm.TinhThanh) && !Provinces.All.Contains(vm.TinhThanh))
            ModelState.AddModelError(nameof(vm.TinhThanh), "Vui lòng chọn tỉnh / thành trong danh sách.");

        int? refId = null, agentId = null;
        if (!string.IsNullOrWhiteSpace(vm.MaGioiThieu))
        {
            refId = await ReferrerAsync(vm.MaGioiThieu, ct) is { } rt ? rt.Id : null;
            if (refId == null) agentId = (await AgentAsync(vm.MaGioiThieu, ct))?.Id;
            if (refId == null && agentId == null) ModelState.AddModelError(nameof(vm.MaGioiThieu), "Mã giới thiệu không đúng. Kiểm tra lại hoặc để trống.");
        }

        var req = new NewTenantRequest
        {
            Ten = vm.TenDonVi, NguoiLienHe = vm.HoTen, SoDienThoai = vm.SoDienThoai, MatKhau = vm.MatKhau,
            Email = vm.Email, DiaChi = vm.TinhThanh, TuDangKy = true, GioiThieuBoiId = refId, DaiLyId = agentId,
        };
        foreach (var e in await _provisioner.ValidateAsync(req))
            ModelState.AddModelError(e.Field == nameof(req.Slug) ? nameof(vm.TenDonVi) : e.Field,
                e.Field == nameof(req.Slug) ? "Tên cần có chữ cái hoặc chữ số." : e.Message);
        if (!ModelState.IsValid) return View(vm);

        var r = await _provisioner.CreateAsync(req, "Tự đăng ký");
        if (!r.Ok)
        {
            ModelState.AddModelError(string.Empty, r.Error!);
            return View(vm);
        }
        var (tenant, owner) = r.Value;
        _log.LogInformation("Chủ trạm tự đăng ký: {Ten} (#{Id}){Ref}", tenant.Ten, tenant.Id, refId != null ? $" — giới thiệu bởi #{refId}" : "");

        await using (var db = _dbf.Create())
        {
            db.AuditLogs.Add(new AuditLog { TenantId = tenant.Id, HanhDong = "Tự đăng ký dùng thử", ChiTiet = $"{tenant.Ten} – {owner.UserName}", UserId = owner.Id, UserName = owner.HoTen });
            _email.Add(db, owner.Email, "chao-mung", $"Chào mừng bạn đến với {_site.Ten}", new[]
            {
                $"Xin chào {owner.HoTen},",
                $"Tài khoản dùng thử của {tenant.Ten} đã sẵn sàng đến hết ngày {tenant.HetHan:dd/MM/yyyy}.",
                $"Đăng nhập bằng số điện thoại {owner.UserName}. Làm theo 6 bước ở trang \"Bắt đầu\" để đưa trạm lên hệ thống và nhận phiếu tích điểm đầu tiên.",
            }, "Mở trang Bắt đầu", _site.Url("/Manage/BatDau"), tenant.Id);
            await db.SaveChangesAsync(ct);
        }

        await _signIn.SignInAsync(owner, isPersistent: true);
        TempData["Success"] = $"Chào mừng {owner.HoTen}! Bạn được dùng thử miễn phí đến hết {tenant.HetHan:dd/MM/yyyy}.";
        return Redirect("/Manage/BatDau");
    }

    [HttpGet("/dieu-khoan")]
    public async Task<IActionResult> DieuKhoan(CancellationToken ct) => View(await OperatorAsync(ct));

    [HttpGet("/quyen-rieng-tu")]
    public async Task<IActionResult> QuyenRiengTu(CancellationToken ct) => View(await OperatorAsync(ct));

    /// <summary>Pháp nhân vận hành — Super Admin sửa ở /Platform/GoiCuoc (bảng BillingSettings).</summary>
    private async Task<OperatorInfo> OperatorAsync(CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var s = await BillingService.SettingsAsync(db, ct);
        return new OperatorInfo(s.TenDonVi, s.DiaChiDonVi, s.MaSoThue);
    }

    private async Task<IActionResult?> PrepareAsync(DangKyViewModel vm, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var s = await BillingService.SettingsAsync(db, ct);
        if (!s.ChoPhepTuDangKy) return View("DangKyDong");
        vm.SoNgayDungThu = await db.Plans.AsNoTracking().Where(p => p.Ma == PlanCodes.DungThu).Select(p => p.SoNgayDungThu).FirstOrDefaultAsync(ct);
        if (vm.SoNgayDungThu <= 0) vm.SoNgayDungThu = 30;
        if (!string.IsNullOrWhiteSpace(vm.MaGioiThieu))
        {
            vm.TenNguoiGioiThieu = (await ReferrerAsync(vm.MaGioiThieu, ct))?.Ten;
            if (vm.TenNguoiGioiThieu == null && await AgentAsync(vm.MaGioiThieu, ct) is { } ag)
            {
                vm.TenNguoiGioiThieu = ag.Ten;
                vm.LaDaiLy = true;
            }
        }
        return null;
    }

    /// <summary>Mã giới thiệu cũng có thể là mã đại lý (chương trình đại lý — hoa hồng cho đại lý, không thưởng ngày).</summary>
    private async Task<Agent?> AgentAsync(string ma, CancellationToken ct)
    {
        var code = AgentRules.NormalizeCode(ma);
        if (code == null) return null;
        await using var db = _dbf.Create();
        return await db.Agents.AsNoTracking().FirstOrDefaultAsync(a => a.Ma == code && a.DangHoatDong, ct);
    }

    /// <summary>Mã giới thiệu = đường dẫn ngắn (slug) của chủ đầu tư đang hoạt động.</summary>
    private async Task<Tenant?> ReferrerAsync(string ma, CancellationToken ct)
    {
        var slug = TextNormalizer.Slug(ma);
        if (string.IsNullOrEmpty(slug)) return null;
        await using var db = _dbf.Create();
        return await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Slug == slug && t.DangHoatDong, ct);
    }
}
