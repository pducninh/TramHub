# TramHub – Phân tích & Thiết kế hệ thống tích điểm trạm sạc

> Phiên bản 0.3 – 08/12/2026. Mã nguồn: `F:\TramHub`. Độc lập 100% (mã nguồn, CSDL, khóa AI, máy chủ).

## 0. Quyết định đã chốt (08/12/2026)

| # | Quyết định |
|---|---|
| 1 | Khách được miễn phí sạc vẫn tích điểm bình thường |
| 2 | 1 kWh = 1 điểm; điểm của từng món quà do chủ trạm tự đặt |
| 3 | **Sản phẩm thương mại, nhiều chủ đầu tư, mỗi chủ đầu tư nhiều trạm** (multi-tenant) |
| 4 | Khách **không cần đăng nhập** để gửi ảnh: chỉ nhập SĐT + ảnh (luồng mục 4.1) |
| 5 | Kho khóa AI đa nhà cung cấp mới (Gemini, OpenAI, Claude…), máy chủ riêng |
| 6 | **Gửi phiếu sạc không cần đăng nhập; đổi điểm BẮT BUỘC đăng nhập** (mục 4.3) — Zalo đã liên kết số do Zalo chia sẻ / mã LK được coi như đã đăng nhập (chốt 09/12) |
| 7 | Ví điểm tách theo chủ đầu tư |
| 8 | Thu phí chủ đầu tư theo gói thời hạn + gói Demo (mục 10) |
| 9 | Tương tác qua Zalo OA (mục 11) |

## 0.1 Mô hình nhiều chủ đầu tư

```
Nền tảng (Super Admin – chủ sản phẩm)
 └─ Chủ đầu tư (Tenant) – gói dịch vụ, hạn sử dụng
     ├─ Trạm sạc (nhiều) – mã trạm VinFast, địa chỉ, đơn giá
     ├─ Nhân viên (gán theo trạm)
     ├─ Danh mục quà (của riêng chủ đầu tư)
     └─ Khách hàng & ví điểm
```
- Mọi bảng nghiệp vụ có cột `TenantId`; EF Core Global Query Filter tự lọc theo chủ đầu tư đang đăng nhập — một chủ đầu tư không bao giờ thấy dữ liệu của chủ đầu tư khác.
- **Khách hàng định danh toàn nền tảng bằng SĐT**, nhưng **ví điểm tách theo chủ đầu tư** (điểm sạc ở trạm A chỉ đổi quà của chủ đầu tư A).
- Gửi ảnh: hệ thống tự nhận ra trạm (và chủ đầu tư) từ địa chỉ trên ảnh; khách cũng có thể vào qua link/QR dán tại trạm (`/t/{mã-trạm}`) để chắc chắn đúng trạm.
- Mã phiên duy nhất trên toàn nền tảng.

## 1. Bài toán

Trạm sạc VinFast (nhượng quyền, mã trạm `C.LDO12762` – Hộ kinh doanh Vũ Thị Hồng Thanh) không có API.
Cần tích điểm cho khách theo số kWh đã sạc, quy đổi điểm thành mã khuyến mãi dịch vụ kèm theo (rửa xe, cà phê…).

Hai nguồn dữ liệu:

| Nguồn | Ai cung cấp | Độ tin cậy | Vai trò |
|---|---|---|---|
| Ảnh chụp màn hình "Lịch sử sạc" trên app VinFast | Khách hàng | Thấp (có thể sửa ảnh, dùng ảnh người khác) | Khách **yêu cầu** tích điểm |
| File Excel chi tiết phiên sạc | Chủ trạm xuất hằng ngày | Cao (nguồn chính thức) | **Xác nhận** – nguồn sự thật |

**Nguyên tắc cốt lõi: điểm chỉ được cộng chính thức khi phiên trên ảnh KHỚP với một dòng trong Excel.**
AI chỉ dùng để đọc ảnh, không dùng để quyết định cộng điểm.

## 2. Phát hiện quan trọng từ dữ liệu mẫu

1. **Mã phiên sạc chứa sẵn thời điểm bắt đầu sạc.** Mã gồm 24 ký tự hex (dạng ObjectId); 8 ký tự đầu là số giây Unix:
   - `6b0e7fad…` → 01/12/2026 15:05 (giờ VN), đúng "Cắm sạc từ 15:05" trên ảnh.
   - `6b09a7fb…` → 27/11/2026 22:55:39, khớp cột "Thời gian bắt đầu sạc" 22:55:40 trong Excel.
   → Kiểm tra được ngay ảnh có bị sửa giờ hay không, kể cả khi chưa có Excel.
2. **Đơn giá cố định 3.858 đ/kWh** (184.065 / 47,71; 138.811 / 35,98). Tiền ≈ kWh × đơn giá là phép kiểm tra thứ hai.
3. Địa chỉ trên ảnh = tên trạm trong Excel → xác định đúng trạm mình.
4. Khách được miễn phí sạc (khuyến mãi VinFast) vẫn có kWh → cần chủ trạm quyết định có tích điểm không (xem mục 9).
5. Excel lưu số dạng văn bản (dấu tam giác xanh) → bộ nhập phải tự chuyển kiểu.

## 3. Vai trò người dùng

| Vai trò | Việc chính |
|---|---|
| **Khách hàng** | Đăng ký bằng SĐT, gửi ảnh phiên sạc, xem điểm & lịch sử, đổi điểm lấy mã khuyến mãi, trình mã QR khi dùng dịch vụ |
| **Nhân viên** | Quét/nhập mã khuyến mãi để xác nhận đã dùng, hỗ trợ khách gửi ảnh, xử lý phiên cần xem lại |
| **Chủ trạm (Admin)** | Nhập file Excel hằng ngày, cấu hình tỷ lệ điểm & danh mục quà, duyệt phiên nghi vấn, xem báo cáo |

## 4. Luồng nghiệp vụ

### 4.1 Khách gửi ảnh tích điểm (không cần đăng nhập)
```
Khách nhập SĐT + chọn ảnh → bấm Gửi
  ├─ SĐT chưa có: "Đây là số mới, tạo tài khoản cho số 09xx xxx 123?"
  │     Đồng ý → tạo tài khoản  |  Không → nhập lại SĐT
  └─ SĐT đã có: "Tài khoản Nguyễn V*** A (09xx xxx 123) – có đúng là bạn?"
        Đúng → tiếp tục  |  Không → nhập lại SĐT
  → Thông báo: "Dự kiến +47 điểm, có hiệu lực sau khi trạm đối soát"
```
Tên hiển thị được che bớt để không lộ thông tin người khác.
**Rủi ro & cách chặn:** vì không có mật khẩu, ai cũng có thể gửi ảnh vào SĐT bất kỳ — chỉ làm người đó *được thêm* điểm, không mất gì. Nhưng **đổi điểm phải xác minh chủ số** (mục 4.3), nếu không người lạ có thể tiêu điểm của người khác.

Sau khi xác nhận SĐT:
```
  → AI đọc ảnh
  → AI đọc ảnh, trả JSON: mã phiên, ngày, giờ cắm/rút, kWh, tiền, địa chỉ
  → Kiểm tra tự động (mục 5)
      ├─ Lỗi rõ ràng (sai trạm, mã đã được người khác dùng, mã sai định dạng) → TỪ CHỐI, nói rõ lý do
      ├─ Đã có dòng Excel khớp → ĐÃ XÁC NHẬN, cộng điểm ngay
      └─ Chưa có Excel ngày đó → CHỜ ĐỐI SOÁT (khách thấy "điểm tạm tính")
```
Khách xem lại kết quả AI đọc trước khi gửi; nếu AI đọc sai, khách sửa được nhưng phiên đó tự chuyển sang "Cần xem lại".

### 4.2 Chủ trạm nhập Excel hằng ngày
```
Tải file .xlsx → hệ thống đọc theo TIÊU ĐỀ cột (không theo vị trí)
  → Lưu từng phiên (bỏ qua mã đã có – nhập lại không sinh trùng)
  → Dòng "Phí sử dụng dịch vụ trạm sạc bổ sung" được ghép theo mã phiên vào tiền phạt quá giờ,
    hưởng 100% cho chủ trạm; không tính vào kWh hoặc điểm
  → Tự đối soát mọi yêu cầu đang "Chờ đối soát" có cùng mã phiên
      ├─ Khớp → xác nhận, cộng điểm, báo khách
      └─ Lệch kWh/giờ quá ngưỡng → "Cần xem lại"
```
Yêu cầu chờ quá N ngày (mặc định 7) mà không có trong Excel → "Không tìm thấy phiên", báo chủ trạm.

### 4.3 Đổi điểm lấy khuyến mãi
Đổi điểm bắt buộc đăng nhập — **hoặc** đổi ngay trên Zalo OA bằng Zalo đã liên kết từ nguồn xác minh (Zalo chia sẻ SĐT, mã LK từ trang đã đăng nhập): nhắn 2 → nhắn số món quà → nhắn 1 → nhận mã + QR (chốt 09/12). SĐT khách tự gõ trên Zalo KHÔNG đủ để đổi. Tài khoản tạo lúc gửi phiếu chỉ là "chưa kích hoạt" (chỉ được nhận điểm).
Kích hoạt (xác minh chủ số) — một lần duy nhất, một trong hai cách:
- **Tại quầy (mặc định, miễn phí):** nhân viên đối chiếu SĐT với biển số xe / tên → bấm "Kích hoạt" → khách đặt mật khẩu ngay trên điện thoại của mình (link/QR có hạn 10 phút).
- **Qua Zalo OA (miễn phí):** khách nhắn OA → OA gửi mã OTP 6 số (tin tư vấn, khách vừa tương tác nên không tốn phí ZNS).

Sau khi kích hoạt: đăng nhập bằng SĐT + mật khẩu (hoặc OTP Zalo) → xem ví từng chủ đầu tư → chọn quà → nhận mã QR → nhân viên quét tại quầy.
Quên mật khẩu → OTP Zalo hoặc nhân viên kích hoạt lại tại quầy.
```
Khách chọn quà (VD Rửa xe – 100 điểm) → trừ điểm → sinh mã (VD EV-7K3Q9P) + QR, có hạn dùng
Khách đến quầy → nhân viên quét QR / nhập mã → xác nhận đã dùng (mỗi mã dùng 1 lần)
Mã hết hạn chưa dùng → hoàn điểm (tùy cấu hình)
```

## 5. Các lớp kiểm tra chống gian lận

| # | Kiểm tra | Khi nào | Nếu sai |
|---|---|---|---|
| 1 | Mã phiên đúng định dạng 24 hex | Ngay khi đọc ảnh | Từ chối |
| 2 | Địa chỉ/tên trạm thuộc danh sách trạm của mình | Ngay | Từ chối |
| 3 | **Mã phiên chưa từng được tích điểm** (khóa duy nhất trong CSDL) | Ngay | Từ chối: "Phiên này đã được tích điểm" |
| 4 | Thời gian giải mã từ mã phiên ≈ giờ cắm sạc trên ảnh (lệch ≤ 2 phút) | Ngay | Cần xem lại |
| 5 | Tiền ≈ kWh × đơn giá (lệch ≤ 1%) | Ngay | Cần xem lại |
| 6 | Phiên trong hạn gửi (≤ 7 ngày) | Ngay | Từ chối |
| 7 | **Khớp dòng Excel**: cùng mã phiên, kWh lệch ≤ 0,05, giờ bắt đầu lệch ≤ 2 phút | Khi có Excel | Cần xem lại |
| 8 | Một khách gửi quá nhiều phiên/ngày, hoặc nhiều phiên chồng giờ | Ngay | Cần xem lại |
| 9 | Ảnh trùng hệt ảnh đã gửi (băm SHA-256 ảnh) | Ngay | Từ chối |

Điểm luôn tính theo **kWh trong Excel**, không theo kWh trên ảnh.

## 6. Quy tắc tích & đổi điểm (cấu hình được)

- Tỷ lệ mặc định: **1 kWh = 1 điểm**, làm tròn xuống. Có thể đặt hệ số theo khung giờ (VD giờ thấp điểm ×1,5) hoặc theo hạng thành viên.
- Điểm có hạn sử dụng (mặc định 12 tháng kể từ ngày cộng).
- Danh mục quà: tên, ảnh, số điểm, số lượng còn, hạn dùng mã sau khi đổi, đang mở/tạm ngưng.
- Mọi biến động điểm ghi vào **sổ cái điểm** (cộng / trừ / hoàn / hết hạn / điều chỉnh tay có lý do) – số dư = tổng sổ cái, không sửa trực tiếp.

## 7. Thiết kế kỹ thuật

### 7.1 Công nghệ
- **.NET 10 (LTS, hỗ trợ đến 11/2028)**: ASP.NET Core 10 MVC + Razor, EF Core 10, SQL Server.
- PWA (cài lên màn hình điện thoại, chụp/chọn ảnh từ máy).
- AI đọc ảnh: Google Gemini 2.5 Flash (rẻ, đọc tiếng Việt tốt), có thể đổi sang Claude/OpenAI qua 1 giao diện `IReceiptReader`. Trả JSON theo lược đồ cố định; AI lỗi → khách nhập tay, phiên vào "Cần xem lại".
- Đọc Excel: EPPlus/ExcelDataReader. QR: QRCoder. Biểu đồ: Chart.js.
- Đăng nhập khách: SĐT + mật khẩu (giai đoạn 1); OTP qua Zalo OA khi trạm có OA.

### 7.2 Cấu trúc solution
```
F:\TramHub\
  TramHub.sln
  src/TramHub.Web/        (MVC, Areas: Customer, Staff, Admin)
  src/TramHub.Core/       (quy tắc thuần: SessionIdDecoder, ClaimValidator, PointRules, ExcelSessionParser)
  src/TramHub.Infrastructure/ (EF Core, AI reader, lưu ảnh)
  tests/TramHub.Tests/    (xUnit – kiểm tra toàn bộ quy tắc ở Core)
  docs/
```
Ảnh khách gửi lưu `App_Data/receipts/` (ngoài wwwroot), chỉ người có quyền xem được.

### 7.3 Cơ sở dữ liệu

| Bảng | Cột chính |
|---|---|
| `Stations` | Id, MaTram (`C.LDO12762`), TenTram, DiaChi, TenNhanDien (các chuỗi để khớp địa chỉ trên ảnh), DonGiaKwh |
| `Chargers` | Id, StationId, Model (`SC_120kW_L_SAS`, `SC_60kW_V3`) – tự thêm khi nhập Excel |
| `Customers` | Id, SoDienThoai (duy nhất), HoTen, BienSo, HangThanhVien, NgayTao |
| `ChargingSessions` (từ Excel) | **MaPhien** (duy nhất), StationId, Model, BatDau, Dung, KetThuc, Kwh, TongTien, TienPhatQuaGio, ImportBatchId |
| `ImportBatches` | Id, TenFile, Sha256, SoDong, SoMoi, SoTrung, NguoiNhap, ThoiGian |
| `PointClaims` (yêu cầu tích điểm) | Id, CustomerId, **MaPhien** (duy nhất), AnhPath, AnhSha256, AiJson, Kwh/BatDau/TongTien theo ảnh, TrangThai (Chờ đối soát / Đã xác nhận / Cần xem lại / Từ chối / Không tìm thấy), LyDo, SessionId (khi khớp), NguoiDuyet |
| `PointLedger` | Id, TenantId, CustomerId, Loai (Cộng/Trừ/Hoàn/HếtHạn/ĐiềuChỉnh), SoDiem, SourceModule + ReferenceId (duy nhất theo cặp + Loai, không khóa ngoại sang bảng module), HetHanLuc, GhiChu |
| `Rewards` | Id, Ten, MoTa, Anh, SoDiem, SoLuongCon, SoNgayHieuLuc, DangMo |
| `Redemptions` | Id, CustomerId, RewardId, **MaKhuyenMai** (duy nhất), HetHan, TrangThai (Chưa dùng/Đã dùng/Hết hạn/Hủy), DungLuc, NhanVienXacNhan |
| `Settings` | Khóa – giá trị: tỷ lệ điểm, ngưỡng lệch, hạn gửi ảnh, hạn điểm |
| `AuditLogs` | Mọi thao tác duyệt, điều chỉnh điểm, xác nhận mã |

### 7.4 Màn hình

- **Khách**: Trang chủ (số điểm, nút "Gửi ảnh sạc"), Gửi ảnh → xem kết quả đọc → Gửi, Lịch sử phiên, Đổi quà, Mã của tôi (QR).
- **Nhân viên**: Quét mã khuyến mãi, Phiên cần xem lại, Tìm khách theo SĐT.
- **Chủ trạm**: Bảng điều khiển (kWh, số phiên, tỷ lệ khách tham gia tích điểm, điểm đã phát/đã đổi), đối chiếu phiên sạc giao khung giờ điện mặt trời theo cấu hình từng ngày với sản lượng PV nhập thủ công theo trạm/ngày, Nhập Excel, Danh sách phiên (đã/chưa tích điểm), Duyệt nghi vấn, Danh mục quà, Khách hàng, Cấu hình, Xuất báo cáo Excel.

## 8. Lộ trình

| Giai đoạn | Nội dung | Kết quả dùng được |
|---|---|---|
| **GĐ1** | Khung dự án, đăng nhập 3 vai trò, trạm, **nhập Excel** + danh sách phiên, bộ giải mã mã phiên | Chủ trạm xem được toàn bộ phiên sạc |
| **GĐ2** | Khách gửi ảnh, AI đọc, 9 lớp kiểm tra, đối soát tự động, sổ cái điểm | Khách tích được điểm |
| **GĐ3** | Danh mục quà, đổi điểm, mã QR, nhân viên xác nhận | Đổi điểm lấy rửa xe/cà phê |
| **GĐ4** | Báo cáo, PWA cài điện thoại, thông báo, triển khai máy chủ | Vận hành thật |

## 9. Bảng bổ sung

Ghi chú bổ sung bảng: `Tenants` (Id, Ten, GoiDichVu, HetHan, TrangThai); `Stations`, `Rewards`, `Redemptions`, `PointLedger`, `PointClaims`, `ChargingSessions`, `ImportBatches`, `Staff` thêm `TenantId`; `Customers` toàn nền tảng; `AiProviders`/`AiKeys` (kho khóa đa nhà cung cấp, mã hóa, xoay vòng khi hết hạn mức).
Thêm: `Customers.KichHoatLuc/MatKhauHash`; `Plans` (gói), `Subscriptions` (Tenant – gói – từ ngày – đến ngày – số tiền – trạng thái), `UsageCounters` (số trạm, số ảnh AI đã đọc trong tháng); `ZaloOaConfigs` (theo Tenant, token mã hóa), `ZaloFollowers` (ZaloUserId ↔ CustomerId theo OA), `ZaloMessageLogs`, `ZaloSessionStates`.

## 10. Gói dịch vụ cho chủ đầu tư (đề xuất)

> **13/12/2026:** mục này đã được chi tiết hóa (vòng đời gói, chính sách thanh toán, thiết kế bảng) trong [`lo-trinh-phat-trien.md`](lo-trinh-phat-trien.md) — khi khác nhau, theo tài liệu mới.

Tính theo **số trạm × thời hạn**, vì chi phí thật của nền tảng tăng theo số trạm và số ảnh AI phải đọc.

| Gói | Thời hạn | Giới hạn | Ghi chú |
|---|---|---|---|
| **Demo** | 30 ngày, 1 lần / chủ đầu tư | 1 trạm, 200 phiếu AI, chưa nối Zalo OA riêng (dùng OA chung của nền tảng) | Hết hạn → chỉ xem, không mất dữ liệu; nâng cấp là dùng tiếp |
| **Tiêu chuẩn** | 3 / 6 / 12 tháng | Theo số trạm đăng ký, 1.000 phiếu AI/trạm/tháng | 6 tháng giảm 5%, 12 tháng giảm 15% |
| **Chuyên nghiệp** | 6 / 12 tháng | Không giới hạn phiếu, Zalo OA riêng, báo cáo nâng cao, nhiều nhân viên | |

- Giá cụ thể (đ/trạm/tháng) do chủ sản phẩm đặt trong trang Super Admin — không cố định trong mã.
- Nhắc gia hạn trước 15 / 7 / 1 ngày (Zalo + email); quá hạn 7 ngày ân hạn → chuyển chỉ xem. **Khách vẫn gửi phiếu được, điểm vẫn ghi nhận** để không ảnh hưởng uy tín trạm; chỉ khóa nhập Excel và đổi quà.
- Thanh toán giai đoạn đầu: chuyển khoản VietQR, Super Admin xác nhận tay; cổng thanh toán tự động làm sau.

## 11. Tương tác qua Zalo OA

Mỗi chủ đầu tư **kết nối OA riêng** (thương hiệu của họ); gói Demo dùng OA chung của nền tảng.
Ràng buộc Zalo: tin tư vấn miễn phí chỉ gửi được trong thời hạn sau lần khách tương tác gần nhất; ngoài thời hạn phải dùng ZNS (tốn phí) — nên hệ thống ưu tiên trả lời ngay khi khách nhắn, và chỉ dùng ZNS nếu chủ đầu tư bật.

**Khách hàng**
| Khách nhắn / làm | Hệ thống |
|---|---|
| Gửi **ảnh phiếu sạc** vào OA | AI đọc → hỏi SĐT nếu chưa liên kết → báo điểm dự kiến (cùng luồng 4.1) |
| `diem` | Số điểm từng ví, điểm chờ đối soát |
| `qua` / `2` | Danh sách quà đánh số → nhắn số món → nhắn 1 xác nhận → nhận mã + ảnh QR (cần Zalo đã liên kết xác minh) |
| `ma` | Các mã khuyến mãi còn hạn (ảnh QR) |
| `otp` | Mã đăng nhập / kích hoạt |
| Tin sai cú pháp | Luôn trả câu chào + menu số 1–6 (1 điểm · 2 quà · 3 mã · 4 OTP · 5 hướng dẫn chụp ảnh · 6 báo cáo — quản trị) |
| (tự động) | Báo "đã cộng X điểm" khi đối soát xong; báo phiếu bị từ chối kèm lý do; nhắc mã sắp hết hạn |

**Chủ trạm / nhân viên** (Zalo liên kết tài khoản quản trị)
- Báo cáo cuối ngày: số phiên, kWh, số phiếu khách gửi, số chờ đối soát.
- Nhắc "chưa nhập Excel ngày hôm qua" lúc 8h.
- Báo phiếu nghi vấn cần xem lại.

Tận dụng từ SchoolManager (sao chép & làm gọn, không tham chiếu): cách nhận webhook, xác thực chữ ký, làm mới access token, trạng thái hội thoại, gom tin nhắc 1 tin/người.

## 12. Lộ trình cập nhật

| GĐ | Nội dung |
|---|---|
| GĐ1 ✅ 08/12 | Khung multi-tenant, Super Admin / Chủ đầu tư / Nhân viên, trạm, nhập Excel, danh sách phiên, giải mã mã phiên |
| GĐ2 ✅ 08/12 | Gửi phiếu không đăng nhập (`/TichDiem`, `/t/{mã trạm}`), kho khóa AI đa nhà cung cấp (Gemini / OpenAI / Claude, xoay vòng theo ưu tiên), kiểm tra chống gian lận, đối soát tự động sau mỗi lần nhập Excel, sổ cái điểm, trang duyệt phiếu |
| GĐ3 ✅ 08/12 | Kích hoạt tài khoản tại quầy (QR 10 phút), đăng nhập khách (cookie riêng), ví theo chủ đầu tư, danh mục quà, đổi quà ra mã EV-XXXX-XXXX + QR, nhân viên quét/nhập mã và xác nhận 1 lần, hủy/hết hạn tự hoàn điểm, điều chỉnh điểm |
| GĐ4 ✅ 09/12 | Zalo OA: OA chung nền tảng + OA riêng từng chủ đầu tư, một webhook `/zalo/webhook` (bắt buộc chữ ký), khách gửi ảnh phiếu qua OA (AI đọc → nhắn SĐT / bấm Chia sẻ → xác nhận 1/0), lệnh `diem` `qua` `ma` (kèm ảnh QR) `otp`, liên kết bằng Zalo chia sẻ SĐT hoặc mã `LK` từ web, đăng nhập / kích hoạt / quên mật khẩu bằng OTP Zalo, thông báo tự động (cộng điểm, từ chối, không tìm thấy phiên, mã sắp hết hạn — gom 1 tin / người, chỉ trong 7 ngày), quản trị liên kết Zalo nhận phiếu cần xem lại, nhắc nhập Excel 8h, báo cáo 21h, lệnh `bc` |
| Ảnh trạm ✅ 09/12 | Tối đa 8 ảnh/trạm, ảnh bìa, thứ tự, chú thích; xử lý ảnh an toàn (xoay EXIF, thu nhỏ, bỏ GPS); ảnh bìa trên thẻ trạm, bản đồ, og:image |
| Trang công khai ✅ 09/12 | Thương hiệu **TramHub – tramhub.vn**: trang chào + tìm trạm (từ khóa không dấu, tỉnh/thành, dịch vụ, tiện ích, "Gần tôi"), bản đồ Leaflet, trang từng trạm (chỉ đường Google Maps, quà đổi điểm, trạm gần đó), sitemap/robots; chủ trạm khai vị trí (bấm bản đồ / dán link Google Maps / vị trí hiện tại), giờ mở cửa, tiện ích, ẩn/hiện công khai |
| GĐ5+ | Xem lộ trình 2027 trong [`lo-trinh-phat-trien.md`](lo-trinh-phat-trien.md) (5A gói cước → 5B tự phục vụ → 6 vận hành → 7 POS → 8 OCPP) |

**Còn để GĐ sau:** hết hạn điểm sau 12 tháng (GĐ5), PWA cài lên màn hình, giới hạn OA riêng theo gói dịch vụ (GĐ5). Chưa thử với Zalo OA thật (cần OA + ứng dụng Zalo đã duyệt quyền gửi tin tư vấn và yêu cầu thông tin người dùng, máy chủ có tên miền HTTPS).

## 13. Trang công khai tramhub.vn & tìm trạm (09/12/2026)

**Mục tiêu:** khách vào `tramhub.vn` thấy trang giới thiệu và tra cứu được vị trí trạm của mọi chủ đầu tư trên hệ thống; trạm là "cửa hàng" công khai của chủ đầu tư, các module sau (café, rửa xe) tự hiện thêm trên cùng trang.

| Đường dẫn | Nội dung |
|---|---|
| `/` | Trang chào: giới thiệu, số trạm / tỉnh, bộ tìm trạm, cách tích điểm, dịch vụ tại trạm (module chưa phát hành ghi "Sắp ra mắt"), mục dành cho chủ trạm |
| `/tram?q=&tinh=&dv=&ti=` | Trang tìm trạm đầy đủ — bộ lọc ghi vào địa chỉ để chia sẻ; `/tram?tinh=Đà Nẵng` là trang theo tỉnh (vào sitemap) |
| `/tram/tim` | JSON cho bản đồ/danh sách (`lat`,`lng` = Gần tôi, `r` = bán kính km, `take` ≤ 200) |
| `/tram/{mã trạm}` | Trang trạm: ảnh bìa lớn + dải ảnh + xem cả bộ (vuốt trên điện thoại), địa chỉ, giờ mở cửa, cổng sạc/công suất, tiện ích, dịch vụ, quà đổi điểm, chỉ đường, tích điểm tại trạm (`/t/{mã}`), trạm gần đó trong 50 km, dữ liệu có cấu trúc schema.org |
| `/robots.txt`, `/sitemap.xml` | Theo `Site:PublicUrl` |

**Dữ liệu trạm công khai** (bảng `Stations`, chủ trạm nhập ở Quản lý → Trạm sạc): `HienThiCongKhai`, `TinhThanh`, `ViDo`/`KinhDo` (WGS84), `GioMoCua`, `SoDienThoai`, `MoTa`, `SoCongSac`, `CongSuatToiDaKw`, `TienIch` (bit: 24/7, Wi-Fi, WC, cà phê, ăn uống, rửa xe, phòng chờ, bãi đỗ, cửa hàng tiện lợi).

**Ảnh giới thiệu trạm** (bảng `StationPhotos`, thêm ở Quản lý → Trạm sạc → Sửa, mục "Ảnh giới thiệu trạm"): tối đa 8 ảnh, 1 ảnh bìa, kéo thả hoặc nút mũi tên đổi thứ tự, chú thích ngắn. Điện thoại thu nhỏ ảnh trước khi gửi; máy chủ xoay đúng chiều, thu nhỏ (1600 px + 640 px), bỏ GPS / thông tin máy chụp, lưu `App_Data/station-photos`. Ảnh bìa hiện trên thẻ kết quả tìm trạm, khung bản đồ và khi chia sẻ link (Zalo/Facebook).

**Kiến trúc:** `IStationDirectory` (nền tảng dùng chung) đọc xuyên chủ đầu tư bằng `SystemDbFactory`, giữ ảnh chụp trong bộ nhớ (5 phút, làm mới ngay khi lưu trạm/chủ đầu tư); tìm kiếm và xếp hạng thuần trong `StationDirectoryRules` (đủ nhanh tới vài nghìn trạm). Trang công khai ghép thêm dữ liệu module ở tầng Web (VD quà đổi điểm qua `LoyaltyCatalog`).

**Tiếp theo (đề xuất):**
- Khi > 5.000 trạm: lọc theo khung bản đồ (bbox) trên SQL + gom cụm ghim (marker cluster).
- Trạng thái trụ sạc trực tuyến (còn trống / đang sạc) khi có nguồn dữ liệu (IoT hoặc API hãng).
- Zalo: lệnh "tram" + chia sẻ vị trí → trả 3 trạm gần nhất (dùng lại `IStationDirectory`).
- Đánh giá của khách; trang đăng ký chủ trạm tự phục vụ (gắn gói Demo 30 ngày); chuyển ảnh sang dịch vụ lưu trữ ảnh/CDN khi đông khách (chỉ thay nơi lưu trong `StationPhotoService` + `/anh/tram`).
- Bản đồ nền trả phí khi lưu lượng lớn (`Site:MapTileUrl`).


## 14. Thống kê theo chủ đề, khách doanh nghiệp & biển số (13/12/2026)

**Đối soát với V-Green.** Phiên sạc tính vào ngày **kết thúc** (`SessionDay`: Kết thúc → Dừng → Bắt đầu), giống báo cáo V-Green; phiên qua nửa đêm thuộc ngày hôm sau. Đã kiểm trên dữ liệu thật: 12/12/2026 = 71 phiên, khớp V-Green.

**Trang Thống kê sạc chia 6 tab** (mỗi tab chỉ tải số liệu của nó, cuộn ngang trên điện thoại):

| Tab | Nội dung |
|---|---|
| Tổng quan | 6 thẻ KPI + so sánh kỳ trước, xu hướng theo ngày, chỉ số nhanh: % phiên có tích điểm, số khách, lượt đổi quà |
| Giờ & trụ sạc | 24 giờ, thứ trong tuần, bản đồ nhiệt, hiệu suất model trụ, theo trạm |
| Lợi nhuận | Cấu hình chia sẻ, điện mặt trời, lợi nhuận theo khung giá EVN, gợi ý khuyến mãi |
| Khách hàng | % phiên có tích điểm theo ngày, khách mới / cũ / sạc ≥ 2 lần, khoảng cách giữa 2 lần sạc, điểm cộng / đổi / tồn, top khách, khách quen vắng 30–180 ngày |
| Dịch vụ & quà | Khách đổi điểm sang loại quà nào (rửa xe, cà phê, nước, đồ ăn…), tỷ lệ dùng mã, rửa xe trả tiền, % lượt khách vừa sạc vừa dùng dịch vụ theo thời gian chờ |
| Doanh nghiệp | Tỷ trọng lượt / kWh / tiền của đội xe, giờ sạc của xe doanh nghiệp so với khách lẻ, xe sạc nhiều có thể là xe dịch vụ (chỉ chủ đầu tư) |

Số liệu khách / dịch vụ / doanh nghiệp chỉ tính phiên có phiếu tích điểm **đã khớp Excel** (Excel không có SĐT, biển số).

**Biển số & "Xe của tôi".** Khách ghi biển số khi gửi phiếu (chọn nhanh xe đã dùng), quản lý tối đa 5 xe ở ví, hoặc nhắn Zalo `xe 51K12345`. Phiếu không ghi biển số tự gắn xe dùng gần nhất. Nhân viên sửa biển số trên phiếu.

**Khách doanh nghiệp** (`/Manage/DoanhNghiep`, chỉ chủ đầu tư): thêm doanh nghiệp, dán danh sách biển số / SĐT tài xế (từ Excel, Zalo), xem số liệu tháng theo xe, xe lâu không sạc, gợi ý xe sạc nhiều để mời hợp tác, xuất báo cáo tháng (Excel, không có SĐT) gửi doanh nghiệp. **Điểm thưởng** ×1,1 – ×2 (tối đa ×3) chỉ áp cho SĐT tài xế chủ trạm nhập, không theo biển số khách tự khai (chống khai khống).

**Hướng tiếp:** báo cáo tháng tự gửi email cho doanh nghiệp; giá sạc / ưu đãi riêng theo doanh nghiệp khi có POS; nhận diện biển số bằng camera tại trạm để đếm cả phiên không gửi phiếu.
