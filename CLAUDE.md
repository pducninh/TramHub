# CLAUDE.md – TramHub (tramhub.vn)

- **Thương hiệu: TramHub — tên miền chính thức `tramhub.vn`** (chốt 09/12/2026). Tên mã đổi từ EVStation sang TramHub ngày 09/12/2026 (project, namespace, CSDL, cookie, bộ khóa mã hóa); mã đổi quà vẫn dạng `EV-XXXX-XXXX`. Mọi chữ hiện cho người dùng và link tuyệt đối lấy từ `SiteOptions` (mục `Site` trong appsettings: `Ten`, `PublicUrl`, liên hệ, bản đồ) — CẤM viết cứng "TramHub" / "tramhub.vn" trong mã.

- **Luôn trả lời bằng tiếng Việt** — người dùng không đọc được tiếng Anh. Giao diện, thông báo lỗi, comment nghiệp vụ đều bằng tiếng Việt.
- Dự án **độc lập 100%** với SchoolManager (`F:\School`): CSDL, khóa AI, máy chủ riêng. Chỉ được sao chép cách làm từ SchoolManager khi cần, không tham chiếu project.
- Thiết kế & quyết định đã chốt: [`docs/thiet-ke-he-thong.md`](docs/thiet-ke-he-thong.md) — đọc trước khi làm giai đoạn mới.

## Công nghệ & lệnh
- .NET 10 (LTS), ASP.NET Core MVC, EF Core 10, SQL Server (`.\SQLEXPRESS`, CSDL `TramHub`), Identity, ClosedXML, Bootstrap 5 + Bootstrap Icons.
```powershell
dotnet build TramHub.slnx
dotnet test TramHub.slnx
dotnet run --project src/TramHub.Web --launch-profile http     # http://localhost:5062
# Đổi cấu trúc CSDL: thêm migration rồi cập nhật (CSDL cục bộ riêng của dự án)
dotnet ef migrations add <Ten> --project src/TramHub.Infrastructure --startup-project src/TramHub.Web --output-dir Data/Migrations
dotnet ef database update --project src/TramHub.Infrastructure --startup-project src/TramHub.Web
```
- Tài khoản Super Admin máy phát triển: `appsettings.Development.json` → `Seed:SuperAdmin` (chỉ tạo khi chưa có Super Admin nào).
- File Excel mẫu (16 phiên thật 27/11/2026): `docs/mau/phien-sac-mau-27-11-2026.xlsx`.

## Cấu trúc — Modular Monolith (tái cấu trúc 09/12/2026)
Một ứng dụng, một CSDL, chia theo **module**; mỗi tầng (Core / Infrastructure / Web) có cùng các thư mục module. Namespace = `TramHub.{Tầng}.{Module}`.
```
src/TramHub.Core/                     quy tắc thuần + bảng (entity), KHÔNG phụ thuộc CSDL
  Shared/        nền tảng dùng chung   Tenancy (ITenantOwned, ITenantContext, Roles) · Tenants (Tenant, Station, StationPhoto, StaffStation)
                                       Customers (Customer, CustomerOtp) · Wallet (SourceModule, IWalletService, PointLedger, PointHold)
                                       Modules/TenantModules (cờ module + Released) · Discovery (Provinces 34 tỉnh, GeoPoint, StationAmenity, StationDirectoryRules) · Media (StationPhotoRules) · Ai (AiKey, AiVisionTask) · Operations (AuditLog, ScheduledJobRun, ServiceResult) · Text
  Loyalty/       tích điểm sạc         Sessions (ChargingSession, ImportBatch, Charger, SessionIdDecoder) · Import (ExcelSessionParser)
                                       Claims (PointClaim, ClaimRules, StationMatcher, ReceiptData + ReceiptPrompt.AiTask) · Rewards (Reward, Redemption, RedemptionCode, PointRules)
  Channels/Zalo/ kênh Zalo OA          ZaloEntities · ZaloEvent · ZaloRules (lệnh, menu, chữ ký, ZaloText)
  Pos/ · CarWash/                      (tạo khi làm module)
src/TramHub.Infrastructure/
  Data/          AppDbContext (ghép cấu hình các module + TỰ gắn bộ lọc chủ đầu tư), SystemDbFactory, DbInitializer, Migrations (KhoiTao, TramCongKhai, AnhTram, TenantSlug, AiKeyGatewayUpgrade)
  Shared/        SharedPlatform.AddSharedPlatform() · Wallet (WalletService, WalletLedger) · Ai (IAiVisionGateway xoay vòng khóa + tạm nghỉ 429/quota, 6 nhà cung cấp gồm OpenAI-Compatible)
                 Customers/CustomerAccountService · Storage/StorageOptions · Persistence/SharedModel · Discovery (IStationDirectory + StationDirectoryCache)
                 Media (ImageProcessor — SkiaSharp: xoay EXIF, thu nhỏ, bỏ EXIF; StationPhotoService)
  Loyalty/       LoyaltyModule.AddLoyaltyModule() · Claims (ClaimService + ClaimCredit, ClaimReconciler, ReceiptReader) · Import/SessionImportService
                 Rewards (RedemptionService, LoyaltyWallets, LoyaltyCatalog) · Persistence/LoyaltyModel
  Channels/Zalo/ ZaloChannel.AddZaloChannel() · ZaloApi · ZaloOAuthService (OAuth v4 PKCE 1 chạm) · ZaloSender (+ ZaloNotify, ZaloOaResolver) · ZaloAccounts (liên kết, OTP)
                 ZaloConversationService (hội thoại menu số) · ZaloReports · ZaloWorker (+ ZaloOutboxProcessor, ZaloDailyJobs 8h/9h/21h) · Persistence/ZaloModel
src/TramHub.Web/                      gốc ghép (composition root) — Program.cs gọi AddSharedPlatform / AddLoyaltyModule / AddZaloChannel
  Areas/Platform (Super Admin: chủ đầu tư + gói dịch vụ, khóa AI + thử đọc ảnh phiếu sạc, OA chung) · Areas/Manage (chủ đầu tư/nhân viên)
  Controllers: Home (trang chào tramhub.vn, /quan-ly chuyển theo vai trò), TimTram (/tram, /tram/tim JSON, /tram/{mã}), Anh (/anh/tram/{trạm}/{tệp}.jpg), Seo (robots.txt, sitemap.xml),
               TaiKhoan (đăng nhập quản trị), TichDiem (công khai: gửi phiếu, /t/{mã trạm}), ZaloApp (Deep-Link Menu Zalo OA: /s/{slug}, /s/{slug}/rewards, /s/{slug}/carwash), Khach (ví, đổi quà, mã — cookie TramHub_Khach),
               ZaloWebhook (/webhook/oa, /zalo/webhook), ZaloOAuth (/oa/callback, /zalo/oauth/callback)
  Infrastructure/ModuleAccess (+ [RequireModule]) · StationScope · Tenancy · CustomerAuth · SiteOptions · FileErrorLog (ghi lỗi khởi động & 500 vào App_Data/logs/)
  Views/Shared/_LayoutSite (trang công khai) · _LayoutZaloApp (Zalo In-App Browser + Bottom Nav) · Site/_TramFinder + _StationCard (bộ tìm trạm) · wwwroot/js/tram-finder.js · wwwroot/js/zalo-app.js · wwwroot/lib/leaflet 1.9.4
tests/TramHub.Tests/                  xUnit + EF InMemory; ArchitectureTests bảo vệ ranh giới module
```
**Luật phụ thuộc (ArchitectureTests — hỏng là phải sửa mã, KHÔNG nới test):**
- `Shared` KHÔNG tham chiếu `Loyalty` / `Pos` / `CarWash` / `Channels`.
- `Loyalty`, `Pos`, `CarWash` KHÔNG tham chiếu lẫn nhau — liên thông chỉ qua hợp đồng ở `Shared` (`IWalletService`, `IAiVisionGateway`, sau này `IIotCarWashDispatcher`).
- `Channels/Zalo` là kênh khách hàng, được gọi module (menu, đổi quà); module chỉ dùng phần thông báo của kênh (`ZaloNotify`, `ZaloText`).
- `Data/AppDbContext` và `Web` là nơi ghép, được tham chiếu mọi module.

**Thêm module mới (VD POS):** `Core/Pos/` (bảng implement `ITenantOwned` nếu thuộc chủ đầu tư) → `Infrastructure/Pos/Persistence/PosModel.cs` (`IEntityTypeConfiguration`, KHÔNG tự viết bộ lọc chủ đầu tư) + DbSet trong `AppDbContext` → `Infrastructure/Pos/PosModule.cs` (`AddPosModule()`) → gọi trong `Program.cs` → trang ở `Areas/Pos` gắn `[RequireModule(SourceModule.Pos)]` + ẩn menu qua `ModuleAccess` → migration → test.

## Quy tắc bắt buộc
1. **Nhiều chủ đầu tư (multi-tenant)**: mọi bảng nghiệp vụ implement `ITenantOwned` — `AppDbContext.ApplyTenantFilters` TỰ gắn bộ lọc `BypassTenantFilter || TenantId == CurrentTenantId` cho mọi bảng như vậy (test `Every_tenant_owned_entity_is_mapped_and_filtered_by_tenant`). `SaveChanges` tự gán `TenantId` và CHẶN ghi sang chủ đầu tư khác — không được gỡ. Chỉ dùng `IgnoreQueryFilters()` cho kiểm tra trùng toàn nền tảng (mã trạm, mã phiên).
2. **Excel là nguồn sự thật**; AI chỉ đọc ảnh, không tự quyết cộng điểm. Điểm tính theo kWh và giờ sạc trong Excel qua `PointRules.Calculate` (mặc định `1 kWh = 1 điểm`; chủ đầu tư cấu hình khung giờ linh hoạt `PointRateRules` ở `/Manage/KhungGioDiem` — hỗ trợ chung chủ đầu tư hoặc riêng từng trạm, khung xuyên nửa đêm, tự chia tỷ lệ theo từng phút khi phiên giao nhiều khung giờ). `MaPhien` duy nhất toàn nền tảng.
3. Nhân viên chỉ thấy trạm được gán: lấy phạm vi qua `StationScope`, không tự viết lại.
4. Mọi trang mặc định phải đăng nhập (`FallbackPolicy`); trang công khai ghi rõ `[AllowAnonymous]`. Thao tác ghi dùng POST + `[ValidateAntiForgeryToken]`.
5. Không dùng `alert/confirm` gốc: nút cần xác nhận dùng `data-confirm="..."`, form dùng `data-loading` (khóa nút + vòng quay) — có sẵn trong `wwwroot/js/site.js`.
6. Thông báo cho người dùng thân thiện, không lộ exception; ghi log bằng `ILogger`. Thao tác quản trị quan trọng ghi `AuditWriter`.
7. Dữ liệu cá nhân lưu ngoài `wwwroot`: ảnh phiếu ở `App_Data/receipts/{chủ đầu tư}/{yyyyMM}/` (chỉ xem qua action có kiểm quyền), ảnh giới thiệu trạm ở `App_Data/station-photos/{trạm}/` (công khai, phát qua `/anh/tram`), khóa mã hóa ở `App_Data/dp-keys` — **sao lưu máy chủ phải gồm cả ba**; mất `dp-keys` là mất khả năng giải mã khóa AI (phải nhập lại).
8. **Luồng khách hàng** (gửi phiếu, ví, đổi quà) không thuộc chủ đầu tư nào → dùng `SystemDbFactory` và TỰ lọc theo khách/trạm; trang quản trị dùng `AppDbContext` theo chủ đầu tư. Cookie khách và cookie quản trị tách riêng.
9. **Điểm chỉ thay đổi qua sổ cái `PointLedgers`** (số dư = tổng), và CHỈ `WalletLedger` / `WalletService` (`Infrastructure/Shared/Wallet`) được thêm bút toán (test `Only_the_wallet_writes_the_point_ledger_and_holds`): cộng từ phiếu qua `ClaimCredit.Add` (ReferenceId = mã phiên), đổi/hoàn qua `RedemptionService` (ReferenceId = Id mã khuyến mãi), điều chỉnh tay có lý do (`WalletLedger.NewAdjustmentReference()`). Không sửa/xóa bút toán. Sổ cái KHÔNG có khóa ngoại sang bảng của module; chỉ mục DUY NHẤT (`SourceModule`, `ReferenceId`, `Loai`) chặn cộng/trừ/hoàn hai lần cho cùng nghiệp vụ.
17. **Gói dịch vụ**: trang của module gắn `[RequireModule(SourceModule.X)]` (chủ đầu tư chưa bật → trang `ModuleTat`) và menu ẩn qua `ModuleAccess`; luồng khách cũng phải tự kiểm (VD `ClaimService.ActiveStations`: trạm hoạt động + chủ đầu tư hoạt động + bật tích điểm). Super Admin bật/tắt ở `Platform/ChuDauTu` (ghi nhật ký "Đổi gói dịch vụ").
18. **Trang công khai tramhub.vn & tìm trạm**: `/` là trang chào cho MỌI người (người quản trị đã đăng nhập thấy nút "Trang quản lý" → `/quan-ly` chuyển theo vai trò; đăng nhập xong mặc định về `/quan-ly`). Trang công khai dùng `_LayoutSite`; trạm công khai CHỈ đọc qua `IStationDirectory` (`Infrastructure/Shared/Discovery`) — quy tắc hiện: `HienThiCongKhai` + trạm hoạt động + chủ đầu tư hoạt động; bản ghi `PublicStation` KHÔNG mang đơn giá, tên nhận diện (test `Public_record_never_exposes_internal_station_fields`). Danh bạ giữ trong bộ nhớ 5 phút, `AppDbContext.SaveChanges` đổi Station/Tenant thì làm mới ngay (sửa bằng SQL tay phải chờ hoặc khởi động lại). Dịch vụ hiện trên trang = module chủ đầu tư bật **và** đã phát hành (`TenantModules.Released` — làm xong POS / rửa xe thì thêm vào đây). Tỉnh/thành lưu đúng tên trong `Provinces.All` (34 tỉnh sau 01/7/2025); tọa độ đọc CHỈ qua `GeoPoint.TryParse` (link Google Maps đầy đủ / "vĩ độ, kinh độ"; link rút gọn không có tọa độ). Bản đồ Leaflet dùng lớp nền `Site:MapTileUrl` (mặc định OpenStreetMap — lưu lượng lớn phải đổi nhà cung cấp). API `/tram/tim` giới hạn 120 lượt/phút/IP. **Ảnh trạm**: tối đa 8 ảnh/trạm, đúng 1 ảnh bìa (ảnh bìa đứng đầu `PublicStation.Anh`, dùng cho thẻ trạm, khung bản đồ, og:image); thêm/xóa/bìa/thứ tự/chú thích CHỈ qua `StationPhotoService`; mọi ảnh công khai đi qua `ImageProcessor` (nhận diện theo nội dung, xoay EXIF, cạnh dài 1600 + bản thu nhỏ 640, JPEG nền trắng, KHÔNG giữ EXIF/GPS); tên tệp ngẫu nhiên 32 hex, không bao giờ ghi đè → `/anh/tram` cho lưu đệm 1 năm. Trình duyệt thu nhỏ ảnh còn 2048 px trước khi gửi (`wwwroot/js/station-photos.js`). Test: `StationDirectoryTests.cs`, `StationPhotoTests.cs`.
10. Phiếu bị từ chối ngay khi gửi KHÔNG lưu (không tạo khách, xóa ảnh tạm); phiếu nhân viên từ chối thì lưu `TuChoi` và chặn mã phiên đó vĩnh viễn. Duyệt tay bắt buộc có phiên trong Excel, điểm theo kWh Excel.
11. Kiểm thử bằng curl trên Windows: tiếng Việt trong tham số dòng lệnh bị đổi thành "?" — gửi qua tệp UTF-8 (`--data-binary @file`), đừng kết luận ứng dụng lỗi font. Chạy SQL vào bảng có chỉ mục lọc bằng `sqlcmd -I`.
12. **Zalo OA**: webhook CHỈ kiểm chữ ký (`X-ZEvent-Signature`, OA Secret Key BẮT BUỘC — thiếu thì không nhận tin) rồi lưu `ZaloInbounds`; xử lý ở `ZaloWorker` (BackgroundService trong tiến trình — chạy MỘT máy chủ). SĐT chỉ được coi là đã xác minh khi đến từ `user_submit_info` (Zalo chia sẻ) hoặc mã "LK" tạo từ trang đã đăng nhập; SĐT khách tự gõ chỉ lưu `SoDienThoaiTam` để gửi phiếu — CẤM dùng để xem điểm / cấp OTP.
13. Thông báo Zalo chỉ xếp hàng qua `ZaloNotify` (không gửi thẳng trong trang quản trị); `ZaloOutboxProcessor` gom 1 tin / người, chỉ gửi trong 7 ngày kể từ lần người nhận nhắn OA, KHÔNG dùng ZNS. Các bảng Zalo là bảng cấp nền tảng (không `ITenantOwned`, OA chung có `TenantId = null`) → trang chủ đầu tư PHẢI tự lọc `TenantId`; OA dùng cho một chủ đầu tư lấy qua `ZaloOaResolver.ForTenantAsync`.
14. Mã OTP lưu băm, 5 phút, sai 5 lần hủy mã, tối đa 5 mã / giờ; KHÔNG ghi mã vào nhật ký (`ZaloText.OtpLog`). Cấu hình máy chủ thật: `Site:PublicUrl` = `https://tramhub.vn` (link trong tin nhắn Zalo cũng dùng địa chỉ này khi `Zalo:PublicUrl` để trống), `Zalo:XacThucTenMien` = mã xác thực tên miền Zalo (thẻ meta).
15. **Giao diện ưu tiên điện thoại (mobile-first) — BẮT BUỘC cho mọi trang khách hàng** (`_LayoutKhach`, `TichDiem`, `Khach`) và trang nhân viên tại trạm (xác nhận mã, phiếu tích điểm):
    - Thiết kế cho màn hình 360–414 px TRƯỚC, rồi mới mở rộng cho máy tính; không cuộn ngang, không bảng nhiều cột (trên điện thoại dùng thẻ / danh sách dọc).
    - Nút chính to, dễ bấm bằng ngón cái (cao ≥ 44 px, `btn-lg`, rộng hết hàng `w-100`), đặt ở cuối màn hình; mỗi màn hình CHỈ một việc chính, tối đa 1 nút chính.
    - Ô nhập: `form-control-lg`; SĐT `type="tel" inputmode="numeric" autocomplete="tel"`; OTP `inputmode="numeric" autocomplete="one-time-code"`; số kWh `inputmode="decimal"`; chữ ≥ 16 px để iPhone không tự phóng to. Hạn chế bắt khách gõ — ưu tiên chọn, chụp ảnh, dán.
    - Câu chữ ngắn, tiếng Việt đời thường, không thuật ngữ kỹ thuật; lỗi nói rõ khách cần làm gì tiếp. Mọi thao tác có phản hồi ngay (`data-loading`), không để khách bấm lần hai.
    - Ảnh nặng phải nén / thu nhỏ trước khi tải lên; trang nhẹ, chạy được trên mạng 4G yếu. Kiểm tra trên khung điện thoại (DevTools) trước khi báo xong.
16. **Zalo là kênh chính của khách** — khách dùng Zalo OA gần như không cần mở web:
    - Mọi việc thường ngày của khách (tích điểm bằng ảnh, xem điểm, xem quà, mã khuyến mãi, nhận thông báo) PHẢI làm được ngay trong Zalo; web chỉ là đường dự phòng (khách không dùng Zalo, OA chưa kết nối, AI đọc lỗi cần nhập tay, đổi quà).
    - Tin nhắn KHÔNG đúng cú pháp → LUÔN trả câu chào + menu số (`ZaloText.Help` + `ZaloMenu`); không bao giờ im lặng hay trả câu "sai lệnh" khô khan. Đang dở phiếu thì nhắc việc đang chờ trước rồi mới hiện menu.
    - Menu chọn bằng MỘT chữ số (1 Xem điểm · 2 Quà · 3 Mã · 4 OTP · 5 Hướng dẫn chụp ảnh · 6 Báo cáo — chỉ quản trị); lệnh chữ (`diem`, `qua`…) vẫn dùng được. Khi đang chờ xác nhận phiếu, "1" = XÁC NHẬN (không phải mục 1). Thêm / đổi mục menu chỉ sửa `ZaloMenu.Items` (câu chào tự theo) và cập nhật test `ZaloTests`.
    - **Đổi quà trên Zalo** (`ZaloConversationService.RewardsAsync` → `PickRewardAsync` → `RedeemPickedAsync`): chỉ khi `ZaloFollower.CustomerId` đã liên kết (nguồn xác minh ở quy tắc 12) — Zalo đó coi như đã đăng nhập, gọi `RedemptionService.RedeemAsync(..., quaZaloDaXacMinh: true)`; CẤM truyền cờ này cho SĐT tự gõ. Trạng thái `chon-qua` / `xac-nhan-qua` (10 phút) tách khỏi trạng thái gửi phiếu (`ZaloStates.IsClaim` / `IsReward`); trong bước đổi quà, số là số món quà, nhắn việc khác thì thôi đổi quà; xóa trạng thái TRƯỚC khi đổi để "1" nhắn lặp không đổi món thứ hai.
    - Tin gửi khách ngắn (đọc trọn trên một màn hình điện thoại), mở đầu bằng biểu tượng cảm xúc chỉ loại tin, link đặt cuối tin.
    - **Menu Zalo OA Deep-Links (không cần API) & OAuth v4 1 chạm**: mỗi chủ đầu tư có `Tenants.Slug` duy nhất (chuẩn hóa qua `TextNormalizer.Slug`) và 3 đường dẫn đích `/s/{slug}` (Tích điểm), `/s/{slug}/rewards` (Đổi quà / Gọi món), `/s/{slug}/carwash` (Rửa xe tự động hoặc báo sắp ra mắt). Khung `_LayoutZaloApp` + `wwwroot/js/zalo-app.js` cung cấp Bottom Nav theo Feature Flags, lưu SĐT bằng `localStorage`, và dùng `<input type="file" accept="image/*">` ẩn bằng `.zalo-file-input` (KHÔNG dùng `d-none` để Zalo WebView iOS/Android mở thư viện ảnh ổn định). Cấu hình Webhook dùng `/webhook/oa` và OAuth Callback dùng `/oa/callback` (tránh chứa chữ `"zalo"` vì Zalo Developers chặn từ khóa này). **Mã QR Zalo OA**: cả `Tenant.ZaloOaUrl` (OA chuỗi) và `Station.ZaloOaUrl` (OA riêng từng trạm — ưu tiên hơn OA chuỗi) đều chuẩn hóa qua `TextNormalizer.ZaloOaUrl` (chỉ nhận OA ID số hoặc tên miền `zalo.me`/`oa.zalo.me`/`zaloapp.com`), tự sinh QR bằng `QRCoder` (`QrImage.DataUri`) để tải in và hiện trên trang công khai `/tram/{mã}`.
19. **Bộ gọi AI Vision đa nhà cung cấp (`Infrastructure/Shared/Ai`)**:
    - Độc lập 100% với SchoolManager (chỉ học theo mô hình `OpenAiCompatibleProviderAdapter` & kiểm tra khóa của `SchoolManager/Areas/AiHub`).
    - Hỗ trợ 6 nhà cung cấp: `Gemini`, `OpenAi`, `Anthropic`, `OpenRouter`, `Groq`, `CustomOpenAi` (có `AiKeys.BaseUrl` tùy chỉnh cho Ollama/LiteLLM/vLLM/Proxy).
    - `RotatingAiVisionGateway` xoay vòng theo `UuTien`; khi khóa gặp HTTP 429 / hết hạn mức (`AiProviderException.IsQuotaOrRateLimit`), tự đặt `AiKeys.TamNghiDen` (5–30 phút) để các lượt sau bỏ qua ngay sang khóa dự phòng; thành công thì xóa `TamNghiDen` & `LoiCuoi`.
    - Super Admin quản trị tại `/Platform/AiKey`: hỗ trợ kiểm tra khóa nhanh trước khi lưu (`Probe`), đặt lại trạng thái tạm nghỉ (`ResetCooldown`), và **thử đọc ảnh phiếu sạc thật** (`TestReceipt` qua `IReceiptReader`).
20. **Ghi lỗi trên hosting IIS (`FileErrorLog` + `web.config`)**:
    - Lỗi khởi động (`500.30`) ghi vào `App_Data/logs/startup-error.log` và `App_Data/logs/stdout_*.log` (`web.config` bật `stdoutLogEnabled="true"`). Lỗi 500 khi chạy ghi vào `App_Data/logs/error-yyyyMMdd.log`. `appsettings.Production.json` luôn nằm trong `.gitignore`.

## Định hướng hệ sinh thái All-in-One (Mục 8 — chốt 09/12/2026)
Nền tảng vận hành trạm sạc đa dịch vụ gồm 3 module liên thông: **(1) Tích điểm sạc (Loyalty — lõi)**, **(2) POS café / đồ ăn nhanh** (kiểu KiotViet), **(3) Rửa xe tự động IoT (ESP32)**. Hiện CHƯA làm giao diện POS / IoT, nhưng mọi thiết kế mới phải theo 4 nguyên tắc:

1. **Bật/tắt module theo gói cước**: cờ `Tenants.EnableLoyalty` (mặc định true), `EnablePos`, `EnableCarWashIoT` (mặc định false). Kiểm CHỈ qua `TenantModules.IsEnabled(tenant, module)` — `Loyalty` và `PartnerRedeem` theo `EnableLoyalty`. Tổ chức **Modular Monolith** — xem mục "Cấu trúc" ở trên (đã áp dụng 09/12/2026).
2. **Ví & sổ cái dùng chung**: khách định danh bằng MỘT SĐT toàn nền tảng (`Customers`), ví tách theo chủ đầu tư (khách × chủ đầu tư) dùng chung cho cả 3 dịch vụ. Sổ cái là `PointLedgers` (tương ứng "PointHistories" trong đặc tả) với `SourceModule` (`Loyalty` = 1, `Pos` = 2, `CarWash` = 3, `PartnerRedeem` = 4) + `ReferenceId` (mã nghiệp vụ: mã phiên sạc · Id mã khuyến mãi · số hóa đơn · mã lượt rửa). KHÔNG lưu cột số dư (`AvailablePoints`): **điểm khả dụng = tổng sổ cái − điểm đang tạm giữ còn hạn** (`WalletLedger.AvailableAsync`) — mọi kiểm tra "đủ điểm" phải dùng số này.
3. **POS** (sau này): bán tại quầy + khách quét QR tại trụ gọi món tại xe; thanh toán hỗn hợp trên 1 hóa đơn (tiền mặt + chuyển khoản QR + điểm). Phần điểm gọi `IWalletService.DeductAsync(customerId, tenantId, points, SourceModule.Pos, soHoaDon)` (hoàn tất hóa đơn → `EarnAsync` nếu có cộng điểm khi mua). Không sửa mã Loyalty để phục vụ POS.
4. **Rửa xe IoT** (sau này): mọi giao tiếp ESP32 đi qua `IIotCarWashDispatcher` — giai đoạn đầu (shared hosting) **HTTP Polling** (ESP32 gọi `GET /api/v1/iot/poll` 2–3 giây/lần nhận lệnh `START` + `duration_sec`), lên VPS chỉ thay bản cài đặt sang **MQTT**, không sửa nghiệp vụ. Trừ điểm theo **Hold → Commit / Release**: `HoldAsync(..., timeout: 8 giây)` → gửi lệnh → ESP32 `ACK` đã đóng điện → `CommitAsync`; quá hạn không ACK thì điểm tự trả (không cần gọi gì), Commit muộn bị từ chối. Lệnh `START` phải mang hạn (ngắn hơn hạn giữ) để ESP32 KHÔNG chạy lệnh cũ nhận muộn — tránh máy chạy mà không trừ điểm.
- `IWalletService` (`EarnAsync`, `DeductAsync`, `HoldAsync`, `CommitAsync`, `ReleaseAsync`, `ReleaseExpiredAsync`, `GetAvailableAsync`): giao dịch Serializable, LŨY ĐẲNG theo (`SourceModule`, `ReferenceId`) — gọi lặp cùng mã trả lại kết quả cũ (`Duplicate`), cùng mã khác số điểm thì từ chối; kiểm khách, chủ đầu tư, cờ module. Bút toán phải chung giao dịch với dữ liệu module (VD tạo mã khuyến mãi + trừ điểm) dùng `WalletLedger` trên cùng `AppDbContext`. Test: `WalletTests.cs`.
