using System.Text.RegularExpressions;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Tests;

/// <summary>
/// Bảo vệ kiến trúc Modular Monolith: ranh giới module, ví điểm một cửa, bộ lọc đa chủ đầu tư.
/// Hỏng test ở đây = mã mới đang phá kiến trúc — sửa mã, KHÔNG nới test.
/// </summary>
public class ArchitectureTests
{
    private static readonly string[] BusinessModules = ["Loyalty", "Pos", "CarWash"];

    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TramHub.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Không tìm thấy thư mục gốc TramHub.slnx");
    });

    /// <summary>Tệp .cs trong src/{Core|Infrastructure}/{folder}/** (bỏ bin/obj/Migrations).</summary>
    private static IEnumerable<(string Rel, string Text)> SourceFiles(string folder) =>
        new[] { "TramHub.Core", "TramHub.Infrastructure" }
            .Select(p => Path.Combine(Root.Value, "src", p, folder))
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj|Migrations)[\\/]"))
            .Select(f => (Path.GetRelativePath(Root.Value, f), File.ReadAllText(f)));

    private static Regex NamespaceRef(params string[] modules) =>
        new($@"TramHub\.(Core|Infrastructure)\.({string.Join('|', modules.Select(Regex.Escape))})\b");

    [Fact]
    public void Shared_platform_does_not_depend_on_any_module_or_channel()
    {
        var bad = NamespaceRef([.. BusinessModules, "Channels"]);
        var violations = SourceFiles("Shared").Where(f => bad.IsMatch(f.Text)).Select(f => f.Rel).ToList();
        Assert.True(violations.Count == 0, "Shared không được tham chiếu module/kênh: " + string.Join(", ", violations));
    }

    [Fact]
    public void Business_modules_do_not_depend_on_each_other()
    {
        var violations = new List<string>();
        foreach (var module in BusinessModules)
        {
            var others = NamespaceRef(BusinessModules.Where(m => m != module).ToArray());
            violations.AddRange(SourceFiles(module).Where(f => others.IsMatch(f.Text)).Select(f => $"{f.Rel} ({module})"));
        }
        Assert.True(violations.Count == 0, "Module gọi chéo module khác (phải đi qua Shared, VD IWalletService): " + string.Join(", ", violations));
    }

    [Fact]
    public void Only_the_wallet_writes_the_point_ledger_and_holds()
    {
        var write = new Regex(@"MoneyLedgers\.Add|new MoneyLedger\b|MoneyHolds\.Add|new MoneyHold\b|PointLedgers\.Add|new PointLedger\b|PointHolds\.Add|new PointHold\b");
        var walletDir = Path.Combine("src", "TramHub.Infrastructure", "Shared", "Wallet");
        var violations = Directory.EnumerateFiles(Path.Combine(Root.Value, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj|Migrations)[\\/]"))
            .Select(f => Path.GetRelativePath(Root.Value, f))
            .Where(rel => !rel.StartsWith(walletDir, StringComparison.OrdinalIgnoreCase))
            .Where(rel => write.IsMatch(File.ReadAllText(Path.Combine(Root.Value, rel))))
            .ToList();
        Assert.True(violations.Count == 0, "Chỉ WalletLedger/WalletService được ghi sổ cái điểm: " + string.Join(", ", violations));
    }

    private static AppDbContext NewContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase("arch-" + Guid.NewGuid()).Options, new FixedTenantContext(1));

    [Fact]
    public void Every_tenant_owned_entity_is_mapped_and_filtered_by_tenant()
    {
        using var db = NewContext();
        var tenantOwned = typeof(ITenantOwned).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ITenantOwned).IsAssignableFrom(t)).ToList();
        Assert.NotEmpty(tenantOwned);
        foreach (var type in tenantOwned)
        {
            var entity = db.Model.FindEntityType(type);
            Assert.True(entity != null, $"{type.Name} implement ITenantOwned nhưng chưa có trong AppDbContext.");
            Assert.True(entity.GetDeclaredQueryFilters().Count > 0, $"{type.Name} chưa có bộ lọc chủ đầu tư.");
        }
    }

    [Fact]
    public void Ledger_entries_are_unique_per_module_reference_and_type()
    {
        using var db = NewContext();
        var ledger = db.Model.FindEntityType(typeof(PointLedger))!;
        Assert.Contains(ledger.GetIndexes(), i => i.IsUnique &&
            i.Properties.Select(p => p.Name).SequenceEqual([nameof(PointLedger.SourceModule), nameof(PointLedger.ReferenceId), nameof(PointLedger.Loai)]));
        Assert.False(ledger.FindProperty(nameof(PointLedger.ReferenceId))!.IsNullable);
        // Sổ cái không có khóa ngoại sang bảng của module (chỉ tới khách hàng).
        Assert.All(ledger.GetForeignKeys(), fk => Assert.Equal(typeof(Customer), fk.PrincipalEntityType.ClrType));
    }

    [Fact]
    public void Every_source_module_maps_to_a_tenant_flag()
    {
        var all = new Tenant { EnableLoyalty = true, EnablePos = true, EnableCarWashIoT = true };
        var none = new Tenant { EnableLoyalty = false, EnablePos = false, EnableCarWashIoT = false };
        foreach (var m in Enum.GetValues<SourceModule>())
        {
            Assert.True(TenantModules.IsEnabled(all, m), $"{m} chưa gắn cờ module trên Tenant.");
            Assert.False(TenantModules.IsEnabled(none, m));
            Assert.NotEqual(m.ToString(), SourceModules.Label(m)); // có nhãn tiếng Việt
        }
    }

    [Fact]
    public void Released_modules_are_not_advertised_before_release()
    {
        var tenant = new Tenant { EnableLoyalty = true, EnablePos = true, EnableCarWashIoT = true };

        Assert.True(TenantModules.IsAvailable(tenant, SourceModule.Loyalty));
        Assert.True(TenantModules.IsAvailable(tenant, SourceModule.CarWash));
        Assert.True(TenantModules.IsAvailable(tenant, SourceModule.Pos)); // POS phát hành GĐ 7
        Assert.False(TenantModules.IsAvailable(new Tenant { EnablePos = false }, SourceModule.Pos));
    }
}
