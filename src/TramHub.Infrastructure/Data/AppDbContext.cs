using System.Reflection;
using TramHub.Core.CarWash;
using TramHub.Core.Pos;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Fleet;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Shared.Discovery;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Data;

/// <summary>
/// CSDL chung của Modular Monolith (một CSDL, một giao dịch xuyên module). Mỗi module tự cấu hình bảng của mình
/// trong thư mục Persistence của module (IEntityTypeConfiguration); tệp này chỉ ghép lại và áp quy tắc đa chủ đầu tư.
/// </summary>
public class AppDbContext : IdentityDbContext<ApplicationUser>
{
    private readonly ITenantContext _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options)
    {
        _tenant = tenant;
    }

    // Đọc trong Global Query Filter — EF tham số hóa theo từng DbContext.
    public int? CurrentTenantId => _tenant.TenantId;
    public bool BypassTenantFilter => _tenant.IsSuperAdmin;

    // ---- Nền tảng dùng chung ----
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Station> Stations => Set<Station>();
    public DbSet<StationPhoto> StationPhotos => Set<StationPhoto>();
    public DbSet<StaffStation> StaffStations => Set<StaffStation>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerOtp> CustomerOtps => Set<CustomerOtp>();
    public DbSet<CustomerVehicle> CustomerVehicles => Set<CustomerVehicle>();
    public DbSet<FleetCompany> FleetCompanies => Set<FleetCompany>();
    public DbSet<FleetVehicle> FleetVehicles => Set<FleetVehicle>();
    public DbSet<FleetDriver> FleetDrivers => Set<FleetDriver>();
    public DbSet<PointLedger> PointLedgers => Set<PointLedger>();
    public DbSet<PointHold> PointHolds => Set<PointHold>();
    public DbSet<MoneyLedger> MoneyLedgers => Set<MoneyLedger>();
    public DbSet<MoneyHold> MoneyHolds => Set<MoneyHold>();
    public DbSet<MoneyTopUp> MoneyTopUps => Set<MoneyTopUp>();
    public DbSet<AiKey> AiKeys => Set<AiKey>();
    public DbSet<AiImageUsage> AiImageUsages => Set<AiImageUsage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ScheduledJobRun> ScheduledJobRuns => Set<ScheduledJobRun>();
    // Gói dịch vụ & thu phí chủ đầu tư (nền tảng dùng chung)
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<BillingSettings> BillingSettings => Set<BillingSettings>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentProof> PaymentProofs => Set<PaymentProof>();
    public DbSet<SubscriptionHistory> SubscriptionHistories => Set<SubscriptionHistory>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<Core.Shared.Integrations.ApiKey> ApiKeys => Set<Core.Shared.Integrations.ApiKey>();
    public DbSet<Core.Shared.Integrations.WebhookEndpoint> WebhookEndpoints => Set<Core.Shared.Integrations.WebhookEndpoint>();
    public DbSet<Core.Shared.Integrations.WebhookEvent> WebhookEvents => Set<Core.Shared.Integrations.WebhookEvent>();
    public DbSet<Core.Shared.Integrations.WebhookDelivery> WebhookDeliveries => Set<Core.Shared.Integrations.WebhookDelivery>();
    public DbSet<AgentCommission> AgentCommissions => Set<AgentCommission>();
    public DbSet<CashEntry> CashEntries => Set<CashEntry>();
    public DbSet<CashHandover> CashHandovers => Set<CashHandover>();
    public DbSet<StationReview> StationReviews => Set<StationReview>();
    public DbSet<ZaloCampaign> ZaloCampaigns => Set<ZaloCampaign>();
    public DbSet<PosProduct> PosProducts => Set<PosProduct>();
    public DbSet<PosOrder> PosOrders => Set<PosOrder>();
    public DbSet<PosOrderLine> PosOrderLines => Set<PosOrderLine>();
    public DbSet<PosSetting> PosSettings => Set<PosSetting>();
    public DbSet<PosShop> PosShops => Set<PosShop>();
    public DbSet<PosShopStaff> PosShopStaffs => Set<PosShopStaff>();
    public DbSet<PosShopPayout> PosShopPayouts => Set<PosShopPayout>();
    public DbSet<PosShopExpense> PosShopExpenses => Set<PosShopExpense>();
    public DbSet<PosTable> PosTables => Set<PosTable>();
    public DbSet<PosOptionGroup> PosOptionGroups => Set<PosOptionGroup>();
    public DbSet<PosOption> PosOptions => Set<PosOption>();
    public DbSet<PosProductOption> PosProductOptions => Set<PosProductOption>();
    public DbSet<PosPromotion> PosPromotions => Set<PosPromotion>();
    public DbSet<PosStock> PosStocks => Set<PosStock>();
    public DbSet<PosStockMove> PosStockMoves => Set<PosStockMove>();
    public DbSet<PosPurchase> PosPurchases => Set<PosPurchase>();
    public DbSet<PosVoid> PosVoids => Set<PosVoid>();
    public DbSet<PosBankPayment> PosBankPayments => Set<PosBankPayment>();
    public DbSet<PosEInvoiceConfig> PosEInvoiceConfigs => Set<PosEInvoiceConfig>();
    public DbSet<PosEInvoice> PosEInvoices => Set<PosEInvoice>();
    public DbSet<PosSoldOut> PosSoldOuts => Set<PosSoldOut>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
    public DbSet<TramHub.Core.Shared.Notifications.EmailMessage> EmailMessages => Set<TramHub.Core.Shared.Notifications.EmailMessage>();

    // ---- Module Tích điểm sạc ----
    public DbSet<Charger> Chargers => Set<Charger>();
    public DbSet<ChargingSession> ChargingSessions => Set<ChargingSession>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<PointClaim> PointClaims => Set<PointClaim>();
    public DbSet<DriverCharge> DriverCharges => Set<DriverCharge>();
    public DbSet<Reward> Rewards => Set<Reward>();
    public DbSet<Redemption> Redemptions => Set<Redemption>();
    public DbSet<PointRateRule> PointRateRules => Set<PointRateRule>();
    public DbSet<ChargingProfitSetting> ChargingProfitSettings => Set<ChargingProfitSetting>();
    public DbSet<ChargingSolarProduction> ChargingSolarProductions => Set<ChargingSolarProduction>();

    // ---- Module Rửa xe tự động IoT ----
    public DbSet<CarWashBay> CarWashBays => Set<CarWashBay>();
    public DbSet<CarWashPackage> CarWashPackages => Set<CarWashPackage>();
    public DbSet<CarWashSession> CarWashSessions => Set<CarWashSession>();
    public DbSet<CarWashSetting> CarWashSettings => Set<CarWashSetting>();
    public DbSet<CarWashPromotion> CarWashPromotions => Set<CarWashPromotion>();
    public DbSet<CarWashPayment> CarWashPayments => Set<CarWashPayment>();
    public DbSet<CarWashFirmware> CarWashFirmwares => Set<CarWashFirmware>();

    // ---- Kênh Zalo OA ----
    public DbSet<ZaloOa> ZaloOas => Set<ZaloOa>();
    public DbSet<ZaloFollower> ZaloFollowers => Set<ZaloFollower>();
    public DbSet<ZaloInbound> ZaloInbounds => Set<ZaloInbound>();
    public DbSet<ZaloOutbound> ZaloOutbounds => Set<ZaloOutbound>();
    public DbSet<ZaloLinkCode> ZaloLinkCodes => Set<ZaloLinkCode>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<ApplicationUser>(e =>
        {
            e.Property(x => x.HoTen).HasMaxLength(150);
            e.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        // Cấu hình bảng của từng module (Shared/Persistence, Loyalty/Persistence, Channels/Zalo/Persistence…).
        b.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        ApplyTenantFilters(b);
    }

    /// <summary>
    /// Gắn bộ lọc chủ đầu tư cho MỌI bảng <see cref="ITenantOwned"/> — bảng mới của module mới tự được bảo vệ,
    /// không phụ thuộc người viết có nhớ khai báo hay không (kiểm thử kiến trúc xác nhận).
    /// </summary>
    private void ApplyTenantFilters(ModelBuilder b)
    {
        var setFilter = typeof(AppDbContext).GetMethod(nameof(SetTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var type in b.Model.GetEntityTypes().Where(t => t.BaseType == null && typeof(ITenantOwned).IsAssignableFrom(t.ClrType)).ToList())
            setFilter.MakeGenericMethod(type.ClrType).Invoke(this, [b]);
    }

    private void SetTenantFilter<T>(ModelBuilder b) where T : class, ITenantOwned =>
        b.Entity<T>().HasQueryFilter(x => BypassTenantFilter || x.TenantId == CurrentTenantId);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTenantRules();
        var directory = TouchesDirectory();
        var wash = CarWashChanges();
        var n = base.SaveChanges(acceptAllChangesOnSuccess);
        if (directory) StationDirectoryCache.Invalidate();
        SignalCarWash(wash, directory);
        return n;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyTenantRules();
        var directory = TouchesDirectory();
        var wash = CarWashChanges();
        var n = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (directory) StationDirectoryCache.Invalidate();
        SignalCarWash(wash, directory);
        return n;
    }

    /// <summary>Cột tủ tự báo mỗi lần hỏi lệnh — đổi các cột này KHÔNG làm mới bộ đệm hỏi lệnh.</summary>
    private static readonly HashSet<string> BayHeartbeatColumns =
        [nameof(CarWashBay.LanCuoiOnline), nameof(CarWashBay.IpGanNhat), nameof(CarWashBay.FirmwareVersion), nameof(CarWashBay.LoiCapNhat)];

    /// <summary>Lượt rửa / khoang / chương trình ESP32 sắp đổi (lấy thực thể trước khi lưu, đọc mã khoang sau khi lưu).</summary>
    private (List<object> Entities, bool All) CarWashChanges()
    {
        var list = new List<object>();
        var all = false;
        foreach (var e in ChangeTracker.Entries())
        {
            if (e.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            switch (e.Entity)
            {
                case CarWashSession:
                    list.Add(e.Entity);
                    break;
                case CarWashBay when e.State != EntityState.Modified
                                     || e.Properties.Any(p => p.IsModified && !BayHeartbeatColumns.Contains(p.Metadata.Name)):
                    list.Add(e.Entity);
                    break;
                case CarWashFirmware:
                    all = true;
                    break;
            }
        }
        return (list, all);
    }

    /// <summary>Báo bộ đệm hỏi lệnh của tủ rửa xe (xem <see cref="CarWashPollSignal"/>).</summary>
    private static void SignalCarWash((List<object> Entities, bool All) wash, bool directory)
    {
        if (wash.All || directory) CarWashPollSignal.BumpAll();
        foreach (var x in wash.Entities)
            CarWashPollSignal.Bump(x switch { CarWashSession s => s.BayId, CarWashBay b => b.Id, _ => 0 });
    }

    /// <summary>Đổi trạm / ảnh trạm / chủ đầu tư → danh bạ công khai tramhub.vn làm mới ngay.</summary>
    private bool TouchesDirectory() => ChangeTracker.Entries()
        .Any(e => e.Entity is Station or Tenant or StationPhoto && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

    /// <summary>
    /// Bản ghi mới tự nhận chủ đầu tư đang đăng nhập; CẤM ghi dữ liệu sang chủ đầu tư khác.
    /// </summary>
    private void ApplyTenantRules()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;

            if (_tenant.IsSuperAdmin)
            {
                if (entry.Entity.TenantId == 0)
                    throw new InvalidOperationException($"{entry.Entity.GetType().Name}: chưa gán chủ đầu tư.");
                continue;
            }

            var current = _tenant.TenantId
                ?? throw new InvalidOperationException("Không xác định được chủ đầu tư của người đang thao tác.");

            if (entry.State == EntityState.Added && entry.Entity.TenantId == 0)
                entry.Entity.TenantId = current;

            if (entry.Entity.TenantId != current)
                throw new InvalidOperationException("Không được ghi dữ liệu của chủ đầu tư khác.");
        }
    }
}
