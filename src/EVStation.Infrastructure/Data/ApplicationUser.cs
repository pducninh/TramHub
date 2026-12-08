using EVStation.Core.Entities;
using Microsoft.AspNetCore.Identity;

namespace EVStation.Infrastructure.Data;

/// <summary>Tài khoản quản trị (Super Admin, chủ đầu tư, nhân viên). UserName = số điện thoại.</summary>
public class ApplicationUser : IdentityUser
{
    public string HoTen { get; set; } = string.Empty;

    /// <summary>Chủ đầu tư; null với Super Admin.</summary>
    public int? TenantId { get; set; }

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Tenant? Tenant { get; set; }
}
