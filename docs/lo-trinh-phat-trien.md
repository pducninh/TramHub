# TramHub – Phân tích hệ thống, đề xuất nâng cấp & lộ trình 2027

> Phiên bản 1.0 – 13/12/2026. Trạng thái: **ĐỀ XUẤT – chờ chủ sản phẩm duyệt**. Giá, hạn mức trong tài liệu là số gợi ý, sẽ cấu hình trong trang Super Admin, không viết cứng trong mã.
> Tài liệu gốc: [`thiet-ke-he-thong.md`](thiet-ke-he-thong.md) (mục 10 đã phác thảo gói dịch vụ — tài liệu này thay thế và chi tiết hóa mục 10).

---

## 1. Hiện trạng hệ thống (rà soát 13/12/2026)

### 1.1 Đã có và dùng được

| Nhóm | Chức năng đã chạy |
|---|---|
| Nền tảng nhiều chủ đầu tư | Tách dữ liệu tự động theo chủ đầu tư, 3 vai trò (Quản trị nền tảng / Chủ đầu tư / Nhân viên theo trạm), nhật ký thao tác, bật/tắt module theo chủ đầu tư |
| Tích điểm sạc (lõi) | Khách gửi ảnh phiếu không cần đăng nhập, AI đọc ảnh (6 nhà cung cấp, xoay vòng khóa), 9 lớp chống gian lận, nhập Excel V-Green, tự đối soát, khung giờ điểm, hệ số điểm doanh nghiệp |
| Ví & đổi quà | Sổ cái điểm dùng chung cho mọi module, tạm giữ điểm (Hold/Commit), mã khuyến mãi EV-XXXX-XXXX + QR, nhân viên xác nhận mã |
| Zalo OA | Webhook có chữ ký, hội thoại menu số, gửi ảnh qua OA, xem điểm, đổi quà, OTP, thông báo gom 1 tin/người, nhắc nhập Excel 8h, báo cáo 21h, Menu Deep-Link `/s/{slug}`, OAuth v4 |
| Rửa xe IoT | Khoang rửa ESP32 (HTTP polling), gói rửa, trả bằng điểm hoặc VietQR, khuyến mãi, thống kê chi phí – lợi nhuận |
| Thống kê | 6 tab (tổng quan, giờ & trụ, lợi nhuận theo khung giá EVN + điện mặt trời + chia sẻ nhượng quyền, khách hàng, dịch vụ & quà, doanh nghiệp), xuất Excel |
| Khách doanh nghiệp | Đội xe dịch vụ, biển số, tài xế, báo cáo tháng gửi doanh nghiệp |
| Trang công khai tramhub.vn | Tìm trạm theo tỉnh/tiện ích/gần tôi, bản đồ, trang từng trạm, ảnh trạm, SEO (sitemap, schema.org) |
| Kỹ thuật | .NET 10, kiến trúc module có test bảo vệ ranh giới, ~200 test tự động, ghi lỗi IIS |

**Đánh giá chung:** phần nghiệp vụ trạm (tích điểm, đối soát, Zalo, rửa xe, thống kê) đã sâu hơn đa số phần mềm cùng phân khúc. **Thiếu lớn nhất là phần "kinh doanh phần mềm"**: chưa có gói cước, hạn dùng, hóa đơn, thanh toán, đăng ký tự phục vụ. Hiện Super Admin tạo chủ đầu tư bằng tay và chủ đầu tư dùng vô thời hạn, không giới hạn.

### 1.2 Vấn đề & rủi ro phát hiện khi rà soát

| # | Mức | Vấn đề | Đề xuất xử lý |
|---|---|---|---|
| R1 | **Khẩn** | `src/TramHub.Web/appsettings.json` (đã đưa lên GitHub) chứa **mật khẩu Super Admin** và SĐT/email cá nhân | Đổi mật khẩu Super Admin ngay; chuyển mục `Seed` sang `appsettings.Development.json` / biến môi trường; nếu kho GitHub công khai thì xóa khỏi lịch sử git |
| R2 | Cao | Chưa có gói cước, hạn dùng, giới hạn → không thu tiền được, không chặn được lạm dụng chi phí AI | Giai đoạn 5A (mục 4) |
| R3 | Cao | Nhiều thay đổi lớn chưa commit (≈40 tệp) | Commit theo từng tính năng trước khi làm giai đoạn mới |
| R4 | Cao | Điểm chỉ được xác nhận khi chủ trạm nhập Excel — chủ trạm quên nhập thì khách chờ, mất niềm tin | Nhận Excel qua Zalo/email (mục 5.1), bảng "trạm chậm nhập Excel" cho Super Admin |
| R5 | Trung bình | Chạy trên shared hosting IIS: app pool tự tắt khi vắng → `ZaloWorker`, dọn rửa xe, nhắc 8h/21h có thể không chạy | Bật "AlwaysRunning" + ping định kỳ; chuyển VPS trước khi > 20 chủ đầu tư hoặc khi rửa xe IoT chạy nhiều trạm |
| R6 | Trung bình | Chưa có kênh email gửi đi — hóa đơn, nhắc gia hạn, khôi phục mật khẩu chủ đầu tư đều cần | Thêm dịch vụ gửi email (SMTP) dùng chung |
| R7 | Trung bình | Chưa sao lưu tự động CSDL + `App_Data` (ảnh phiếu, ảnh trạm, `dp-keys`) | Sao lưu hằng ngày ra nơi khác máy chủ, giữ 30 ngày, thử khôi phục mỗi quý |
| R8 | Trung bình | Chưa đo chi phí theo chủ đầu tư (số ảnh AI, số tin Zalo) | Bảng `UsageCounters` (mục 4.6) |
| R9 | Trung bình | Luật Bảo vệ dữ liệu cá nhân (hiệu lực 01/01/2026): hệ thống lưu SĐT, biển số, ảnh phiếu | Điều khoản sử dụng + chính sách quyền riêng tư, ghi nhận đồng ý khi khách gửi phiếu, chức năng xóa dữ liệu khách theo yêu cầu, hợp đồng xử lý dữ liệu với chủ đầu tư (nên hỏi luật sư) |
| R10 | Thấp | Điểm chưa có hạn (thiết kế ghi 12 tháng) → nợ điểm tích lũy mãi | Hết hạn điểm (mục 5.3) |
| R11 | Thấp | `VietQrBuilder` nằm trong module Rửa xe — phần thanh toán gói cước (thuộc `Shared`) không được tham chiếu sang | Chuyển sang `Core/Shared/Payments` khi làm 5A |

---

## 2. Thị trường & đối tượng khách hàng

Khách hàng của TramHub là **chủ trạm sạc** trên toàn quốc, chia 3 nhóm:

| Nhóm | Đặc điểm | Cần gì nhất | Gói phù hợp |
|---|---|---|---|
| **Hộ kinh doanh nhượng quyền 1–2 trạm** (VD trạm V-Green) | Không có IT, dùng điện thoại là chính, nhạy cảm giá, quan tâm doanh thu & giữ khách | Tích điểm giữ khách, thống kê dễ hiểu, báo cáo qua Zalo, giá rẻ | Cơ bản |
| **Chủ trạm có dịch vụ kèm** (café, rửa xe, tạp hóa) | Muốn bán thêm cho khách đang chờ sạc 30–60 phút | Đổi điểm sang dịch vụ, rửa xe tự động, gọi món tại xe | Chuyên nghiệp + module thêm |
| **Chuỗi 5–50 trạm, doanh nghiệp, đội xe dịch vụ** | Có kế toán, cần hóa đơn VAT, nhiều nhân viên | Quản lý tập trung, phân quyền, báo cáo hợp nhất, hợp đồng doanh nghiệp | Chuỗi |

**Lợi thế cạnh tranh nên giữ:** (1) làm được với trạm KHÔNG có API (đọc ảnh + Excel), (2) khách dùng ngay trong Zalo, không cài app, (3) gộp sạc + café + rửa xe vào một ví điểm, (4) trang tìm trạm tramhub.vn mang khách mới về cho chủ trạm.

---

## 3. Chính sách gói dịch vụ & thanh toán (đề xuất)

### 3.1 Bảng gói

Tính theo **số trạm × thời hạn** (chi phí nền tảng tăng theo số trạm và số ảnh AI).

| | **Dùng thử (Demo)** | **Cơ bản** | **Chuyên nghiệp** | **Chuỗi** |
|---|---|---|---|---|
| Giá gợi ý | 0 đ – 30 ngày | 199.000 đ/trạm/tháng | 399.000 đ/trạm/tháng | Từ 10 trạm – báo giá riêng |
| Số trạm | 1 | Theo số đăng ký | Theo số đăng ký | Theo hợp đồng |
| Phiếu AI / trạm / tháng | 200 (cả kỳ) | 500 | 3.000 | Theo hợp đồng |
| Nhân viên / trạm | 2 | 3 | 10 | Không giới hạn |
| Zalo OA | OA chung TramHub | OA chung TramHub | **OA riêng** thương hiệu chủ trạm | OA riêng |
| Tích điểm, đổi quà, Excel, Zalo | ✔ | ✔ | ✔ | ✔ |
| Thống kê tổng quan, khách hàng | ✔ | ✔ | ✔ | ✔ |
| Thống kê lợi nhuận, điện mặt trời, chia sẻ nhượng quyền | ✔ | — | ✔ | ✔ |
| Khách doanh nghiệp (đội xe) | ✔ | — | ✔ | ✔ |
| Xuất báo cáo Excel | ✔ | ✔ | ✔ | ✔ |
| API / tên miền riêng / hỗ trợ ưu tiên | — | — | — | ✔ |

**Module thêm (mua kèm mọi gói trả phí):**

| Module | Giá gợi ý |
|---|---|
| Rửa xe tự động IoT | 149.000 đ/khoang/tháng |
| POS café / đồ ăn (khi phát hành) | 199.000 đ/trạm/tháng |
| Phiếu AI vượt hạn mức | 300 đ/phiếu (tính vào hóa đơn kỳ sau) hoặc mua gói 1.000 phiếu |

**Giảm giá theo kỳ trả trước:** 1 tháng 0% · 3 tháng 0% · 6 tháng 5% · 12 tháng 15% · 24 tháng 25%.

> Gói Demo mở đủ tính năng Chuyên nghiệp để chủ trạm thấy hết giá trị, nhưng giới hạn 1 trạm, 200 phiếu AI, dùng OA chung.

### 3.2 Vòng đời một chủ đầu tư

```
 Đăng ký ─► DÙNG THỬ (30 ngày) ──thanh toán──► ĐANG HOẠT ĐỘNG ◄──gia hạn──┐
                │                                   │                      │
                │ hết hạn                           │ hết hạn              │
                ▼                                   ▼                      │
          ÂN HẠN 7 ngày (đủ chức năng, banner đỏ, nhắc mỗi ngày) ─thanh toán┘
                │ hết ân hạn
                ▼
          CHỈ XEM (tối đa 90 ngày) ─thanh toán──► ĐANG HOẠT ĐỘNG
                │ quá 90 ngày
                ▼
          TẠM NGƯNG (giữ dữ liệu thêm 12 tháng) ─thanh toán──► ĐANG HOẠT ĐỘNG
                │ quá 12 tháng, báo trước 30 ngày
                ▼
          XÓA DỮ LIỆU (sau khi cho tải bản xuất toàn bộ)
```

| Trạng thái | Chủ đầu tư / nhân viên | Khách hàng |
|---|---|---|
| **Dùng thử / Đang hoạt động** | Đầy đủ theo gói | Đầy đủ |
| **Ân hạn (7 ngày)** | Đầy đủ, banner "Gói hết hạn ngày …, còn X ngày ân hạn" + nút Thanh toán | Đầy đủ (khách không biết) |
| **Chỉ xem** | Xem, xuất dữ liệu, **vẫn xác nhận mã quà đã cấp** (không để khách mất quyền lợi). Khóa: nhập Excel, tạo quà, sửa cấu hình, thêm nhân viên | Vẫn gửi phiếu, điểm ghi nhận ở trạng thái chờ; **tạm dừng đổi quà mới**; mã đã có vẫn dùng được |
| **Tạm ngưng** | Chỉ đăng nhập để thanh toán và tải dữ liệu | Trạm ẩn khỏi tramhub.vn; Zalo trả lời "Chương trình tích điểm tại trạm đang tạm dừng"; điểm giữ nguyên |

Lý do giữ cho khách gửi phiếu khi chủ trạm quá hạn (đã chốt ở thiết kế cũ): không làm mất uy tín trạm với khách; khi chủ trạm gia hạn, nhập Excel là tất cả phiếu tự đối soát.

### 3.3 Quy định dùng thử (chống lạm dụng)

- Mỗi chủ đầu tư dùng thử **một lần**, nhận diện bằng: SĐT chủ, mã số thuế (nếu có) và **mã trạm VinFast** (đã duy nhất toàn nền tảng — một trạm không thể dùng thử lần hai dưới tên khác).
- Super Admin được **gia hạn dùng thử thêm 15 ngày, tối đa 1 lần**, bắt buộc ghi lý do (ghi nhật ký).
- Hết 200 phiếu AI trong thời gian thử: khách vẫn gửi phiếu, chuyển sang nhập tay kWh (không gọi AI) và báo chủ trạm "đã dùng hết lượt AI dùng thử".
- Dữ liệu dùng thử **giữ nguyên** khi chuyển sang trả phí.

### 3.4 Chính sách thanh toán

1. **Trả trước theo kỳ.** Hóa đơn kỳ mới được tạo **15 ngày** trước ngày hết hạn; hạn thanh toán = ngày hết hạn.
2. **Hình thức (giai đoạn đầu):** chuyển khoản qua **VietQR động** — mã QR đã có sẵn số tài khoản TramHub, số tiền và nội dung riêng của từng hóa đơn (VD `TH 2027 0123`). Khách quét bằng bất kỳ ứng dụng ngân hàng nào.
3. **Xác nhận thanh toán:**
   - GĐ 5A: Super Admin bấm "Đã nhận tiền" (nhập mã giao dịch ngân hàng).
   - GĐ 5B: **tự động** qua dịch vụ theo dõi biến động số dư tài khoản (SePay / Casso / PayOS — chọn 1 khi triển khai) gửi webhook → hệ thống khớp nội dung chuyển khoản → kích hoạt gói trong ~1 phút, gửi Zalo + email xác nhận.
4. **Chuyển thiếu / thừa:** thiếu ≤ 10.000 đ vẫn kích hoạt (ghi chênh lệch); thiếu nhiều hơn → hóa đơn "Thanh toán một phần", báo số còn thiếu. Thừa → cộng vào **số dư tài khoản** của chủ đầu tư, tự trừ vào hóa đơn sau.
5. **Thêm trạm giữa kỳ:** tính tiền theo số ngày còn lại của kỳ (làm tròn lên theo ngày), trạm dùng được ngay khi thanh toán. **Bớt trạm:** có hiệu lực từ kỳ sau, không hoàn tiền phần đã trả.
6. **Nâng gói giữa kỳ:** trả phần chênh lệch theo ngày còn lại, nâng ngay. **Hạ gói:** áp dụng từ kỳ sau.
7. **Hoàn tiền:** hoàn 100% nếu yêu cầu trong **7 ngày** kể từ lần thanh toán **đầu tiên**; ngoài ra không hoàn tiền, trừ trường hợp lỗi từ phía TramHub.
8. **Cam kết chất lượng:** thời gian hoạt động ≥ 99,5%/tháng; tháng nào thấp hơn, cộng bù số ngày sử dụng tương ứng × 3.
9. **Thay đổi giá:** báo trước 30 ngày; kỳ đã thanh toán giữ nguyên giá cũ.
10. **Hóa đơn VAT:** chủ đầu tư nhập thông tin xuất hóa đơn (tên đơn vị, MST, địa chỉ, email nhận). GĐ 5A xuất tay; GĐ 6 tích hợp nhà cung cấp hóa đơn điện tử (MISA meInvoice / Viettel S-Invoice / VNPT). **Thuế suất GTGT để cấu hình** — dịch vụ phần mềm có thể thuộc diện không chịu thuế GTGT, cần kế toán xác nhận trước khi phát hành.
11. **Giới thiệu chủ trạm mới:** người giới thiệu được **+1 tháng** miễn phí khi người được giới thiệu thanh toán lần đầu; người được giới thiệu giảm 10% kỳ đầu.
12. **Đại lý / cộng tác viên** (GĐ 7): hoa hồng 20% doanh thu năm đầu của chủ đầu tư do đại lý mang về.

### 3.5 Nhắc gia hạn (tự động)

| Thời điểm | Kênh | Nội dung |
|---|---|---|
| Trước 15 ngày | Zalo + email | Hóa đơn kỳ mới + mã QR thanh toán |
| Trước 7 ngày, 3 ngày, 1 ngày | Zalo + banner trong trang quản lý | Nhắc ngắn, nút "Thanh toán ngay" |
| Ngày hết hạn → hết ân hạn | Zalo mỗi ngày + banner đỏ | "Còn X ngày ân hạn" |
| Chuyển chỉ xem / tạm ngưng | Zalo + email | Báo rõ chức năng nào bị khóa, khách hàng bị ảnh hưởng ra sao |
| Dùng thử: ngày 3, 15, 25, 28, 30 | Zalo | Ngày 3: hướng dẫn bắt đầu; 15: số liệu đạt được ("trạm đã tích điểm cho 37 khách"); 25–30: mời chọn gói |

Tin nhắc chủ trạm qua Zalo dùng tài khoản Zalo quản trị đã liên kết (đã có), xếp hàng qua `ZaloNotify` như mọi thông báo khác.

---

## 4. Thiết kế kỹ thuật phần gói cước (GĐ 5A–5B)

Gói cước là **nền tảng dùng chung** (không phải module bán): đặt trong `Shared/Billing` ở cả 3 tầng. Tuân thủ luật phụ thuộc hiện có.

### 4.1 Bảng dữ liệu

| Bảng | Thuộc | Cột chính |
|---|---|---|
| `Plans` | Nền tảng | Ma (`DEMO`, `CO_BAN`, `CHUYEN_NGHIEP`, `CHUOI`), Ten, GiaTramThang, GioiHanPhieuAi, GioiHanNhanVienTram, TinhNang (cờ bit), DangBan, ThuTu |
| `PlanAddons` | Nền tảng | Module (`SourceModule`), DonVi (trạm/khoang), GiaThang |
| `BillingCycles` | Nền tảng | SoThang (1/3/6/12/24), PhanTramGiam |
| `Subscriptions` | Chủ đầu tư (`ITenantOwned`) | PlanId, TuNgay, DenNgay, SoTram, Addons (JSON), LaDungThu, GiaHanDungThu, TrangThai |
| `Invoices` | Chủ đầu tư | SoHoaDon (duy nhất, `TH-2027-000123`), Ky, TienTruocGiam, Giam, ThueSuat, TongTien, DaTra, HanThanhToan, NoiDungChuyenKhoan (duy nhất), TrangThai (Nháp / Chờ thanh toán / Một phần / Đã thanh toán / Hủy), ThongTinXuatHoaDon |
| `Payments` | Chủ đầu tư | InvoiceId?, SoTien, Nguon (Tay / Webhook ngân hàng / Số dư), MaGiaoDichNganHang (**duy nhất** — chống cộng tiền 2 lần), NguoiXacNhan, ThoiGian |
| `TenantCredits` | Chủ đầu tư | Sổ cái số dư tài khoản (tiền thừa, thưởng giới thiệu) — giống `PointLedgers`: chỉ thêm, không sửa |
| `UsageCounters` | Chủ đầu tư | Thang, PhieuAi, TinZalo, LuotRuaXe — tăng ngay khi phát sinh |
| `Coupons` | Nền tảng | Ma, PhanTramGiam / SoTienGiam, HetHan, SoLanToiDa |

### 4.2 Quy tắc thuần (Core, có test)

- `SubscriptionRules.Evaluate(subscription, now)` → `TenantAccess { TrangThai, ConLaiNgay, ChoGhi, ChoDoiQua, ChoKhachGuiPhieu, HienCongKhai }` — **một chỗ duy nhất** quyết định quyền theo vòng đời mục 3.2.
- `PlanFeatures.Has(plan, feature)` — tính năng theo gói (`ZaloOaRieng`, `ThongKeLoiNhuan`, `DoanhNghiep`, `Api`…).
- `BillingRules.Quote(plan, soTram, addons, soThang, coupon)` → bảng giá chi tiết; `Prorate(...)` cho thêm trạm / nâng gói giữa kỳ.
- `PaymentMatcher.Match(noiDungChuyenKhoan, soTien, hoaDonDangCho)` — khớp nội dung chuyển khoản (bỏ dấu, bỏ khoảng trắng, ngân hàng hay chèn tiền tố).

### 4.3 Điểm chặn (ghép vào chỗ đã có, không viết rải rác)

| Chỗ hiện có | Thêm |
|---|---|
| `TenantModules.IsEnabled` | Module chỉ bật khi cờ module **và** gói còn quyền (mở rộng hàm này, giữ quy tắc "kiểm CHỈ qua đây") |
| `ModuleAccess` / `[RequireModule]` | Thêm `[RequireWriteAccess]` cho thao tác ghi → trạng thái Chỉ xem chuyển trang "Gói đã hết hạn" |
| `ClaimService.ActiveStations` | Vẫn nhận phiếu khi Chỉ xem; dừng khi Tạm ngưng |
| `RedemptionService.RedeemAsync` | Chặn đổi quà mới khi Chỉ xem / Tạm ngưng; xác nhận mã đã cấp vẫn được |
| `IStationDirectory` | Ẩn trạm của chủ đầu tư Tạm ngưng |
| `RotatingAiVisionGateway` (qua `IReceiptReader`) | Tăng `UsageCounters.PhieuAi`; vượt hạn mức gói Demo → nhập tay |
| Tạo trạm / nhân viên | Kiểm số trạm, số nhân viên theo gói |

### 4.4 Màn hình

| Ai | Đường dẫn | Nội dung |
|---|---|---|
| Chủ đầu tư | `/Manage/GoiDichVu` | Thẻ gói hiện tại + ngày hết hạn + thanh hạn mức (phiếu AI, trạm, nhân viên); nút **Gia hạn / Nâng gói**; chọn kỳ → xem giá → mã VietQR lớn (lưu ảnh QR được); lịch sử hóa đơn; thông tin xuất hóa đơn. Ưu tiên điện thoại: thẻ dọc, 1 nút chính |
| Chủ đầu tư | Banner trên mọi trang quản lý | Hiện khi còn ≤ 15 ngày, ân hạn, chỉ xem |
| Super Admin | `/Platform/GoiCuoc` | Sửa bảng gói, giá, giảm giá theo kỳ, module thêm, mã giảm giá |
| Super Admin | `/Platform/HoaDon` | Hóa đơn chờ thanh toán, xác nhận tay, giao dịch ngân hàng chưa khớp (gán tay) |
| Super Admin | `/Platform` (bảng điều khiển) | Doanh thu tháng định kỳ (MRR), số chủ đầu tư theo trạng thái, sắp hết hạn 15 ngày, tỷ lệ dùng thử → trả phí, rời bỏ, chi phí AI theo chủ đầu tư |
| Super Admin | `ChuDauTu/ChiTiet` | Thêm thẻ gói + hóa đơn + "Gia hạn dùng thử" + "Tặng ngày sử dụng" (bắt buộc lý do, ghi nhật ký) |
| Công khai | `/bang-gia` | Bảng giá đọc từ `Plans` (không viết cứng), câu hỏi thường gặp, nút "Dùng thử 30 ngày" |

### 4.5 Tác vụ nền (thêm vào bộ lịch hằng ngày, dùng `ScheduledJobRun` chống chạy trùng)

- 0h05: cập nhật trạng thái gói; tạo hóa đơn kỳ mới trước 15 ngày; xếp hàng tin nhắc (mục 3.5).
- Mỗi lần nhận webhook ngân hàng: lưu giao dịch → khớp → kích hoạt (lũy đẳng theo `MaGiaoDichNganHang`).

### 4.6 Test bắt buộc

Vòng đời trạng thái theo ngày (biên 0h, ân hạn đúng 7 ngày), tính giá + giảm giá + làm tròn, tính theo ngày còn lại, khớp nội dung chuyển khoản nhiều kiểu ngân hàng, giao dịch trùng không cộng 2 lần, Chỉ xem vẫn xác nhận mã quà, khách vẫn gửi phiếu, trạm Tạm ngưng ẩn khỏi danh bạ, ArchitectureTests: `Shared/Billing` không tham chiếu module.

---

## 5. Chức năng tiện ích đề xuất cho chủ trạm toàn quốc

Sắp theo **giá trị cho chủ trạm / công sức làm**.

### 5.1 Giảm việc tay (ưu tiên cao)
- **Gửi Excel V-Green qua Zalo hoặc email**: chủ trạm chuyển tiếp tệp Excel vào Zalo OA (hoặc gửi tới địa chỉ email riêng của trạm) → tự nhập + đối soát + trả kết quả "Đã nhập 71 phiên, xác nhận 18 phiếu". Bỏ bước mở máy tính.
- **Trình hướng dẫn khởi tạo (onboarding)** cho chủ đầu tư mới: 5 bước trên điện thoại — tạo trạm (dán link Google Maps), đặt quà mẫu, in pano QR (đã có mẫu `docs/pano`), liên kết Zalo quản trị, nhập Excel đầu tiên. Có thanh tiến độ.
- **Đăng ký tự phục vụ** `tramhub.vn/dang-ky`: SĐT + OTP Zalo → tạo chủ đầu tư ở trạng thái Dùng thử ngay (hiện phải chờ Super Admin tạo tay).

### 5.2 Vận hành trạm
- **Sổ thu – chi trạm**: tiền điện EVN, thuê mặt bằng, lương, bảo trì, vật tư → **lãi/lỗ thật** từng trạm từng tháng (bổ sung cho tab Lợi nhuận đang chỉ tính theo khung giá điện).
- **Sự cố & bảo trì trụ**: dán QR trên từng trụ → khách bấm "Báo trụ lỗi" (chọn lỗi có sẵn + ảnh) → báo Zalo chủ trạm; nhật ký sửa chữa, lịch bảo trì định kỳ, thống kê thời gian trụ hỏng.
- **Xếp hàng sạc qua Zalo**: trạm đông → khách bấm "Xếp hàng" → nhân viên bấm "Trụ trống" → hệ thống nhắn khách kế tiếp. Rất hữu ích cho trạm hay phải chờ.
- **Ứng dụng nhân viên (PWA)**: cài lên màn hình điện thoại, quét mã quà bằng camera, xem phiếu cần duyệt, nhận thông báo đẩy.
- **Giao ca & sổ quỹ** — đã làm phần chốt ca tiền mặt (27/12/2026): nhân viên nộp tiền mặt rửa xe + bán hàng, chủ trạm đếm và xác nhận, ghi chênh lệch (`/Manage/ChotCa`). Chưa làm: tiền lẻ đầu ca.
- **Ví tiền trả trước** — đã làm cho rửa xe (27/12/2026, `/Manage/ViTien`, mặc định tắt từng chủ trạm). Số dư tiền (đồng) tách khỏi điểm thưởng; chủ dự án chốt: không phải xin phép, xuất hóa đơn khi khách dùng. Chưa làm: trả tiền café bằng ví, khuyến mãi nạp (nạp 500k tặng thêm), gói lượt rửa.

### 5.3 Giữ khách & tăng doanh thu
- **Hạng thành viên** (Thường / Bạc / Vàng theo kWh 90 ngày) với hệ số điểm riêng — chỉ là thêm một hệ số vào `PointRules.Calculate`.
- **Hết hạn điểm** sau 12 tháng (cấu hình), nhắc khách trước 30 ngày qua Zalo → kéo khách quay lại đổi quà.
- **Chiến dịch Zalo**: gửi ưu đãi cho nhóm khách (khách quen vắng 30 ngày — đã có danh sách ở tab Khách hàng), trong giới hạn tin tư vấn miễn phí 7 ngày; ZNS trả phí là tùy chọn của chủ trạm.
- **Khách giới thiệu khách**: mã giới thiệu, cả hai được điểm khi người mới có phiên sạc đầu tiên đã khớp Excel.
- **Đối tác đổi điểm quanh trạm** (`PartnerRedeem` đã có sẵn trong sổ cái): quán ăn, tiệm sửa xe gần trạm nhận mã quà; chủ trạm đối soát với đối tác cuối tháng.
- **Đánh giá trạm** (sao + nhận xét, chỉ khách có phiên sạc thật) hiện trên tramhub.vn → tăng SEO và niềm tin.

### 5.4 Mở rộng nguồn dữ liệu (dài hạn)
- **OCPP 1.6J**: kết nối trực tiếp trụ sạc không phải VinFast (nhiều hãng trụ đang bán ở VN hỗ trợ) → phiên sạc thời gian thực, trạng thái trụ còn trống trên tramhub.vn, **không cần ảnh / Excel**, tự cộng điểm khi kết thúc phiên. Đây là bước mở thị trường ra ngoài hệ V-Green.
- **API mở + webhook** cho chuỗi (gói Chuỗi): đồng bộ sang phần mềm kế toán / CRM của họ.
- **Tên miền riêng / nhãn trắng** cho chuỗi lớn (VD `diem.tenchuoi.vn`).

### 5.5 Nền tảng & tuân thủ
- Điều khoản sử dụng, chính sách quyền riêng tư, ghi nhận đồng ý, xóa dữ liệu khách theo yêu cầu (R9).
- **Hóa đơn điện tử cho POS**: hộ kinh doanh bỏ thuế khoán từ 2026, hộ có doanh thu lớn phải dùng hóa đơn điện tử khởi tạo từ máy tính tiền → POS của TramHub nên tích hợp sẵn (điểm bán hàng mạnh khi làm module POS). Cần kiểm tra lại quy định hiện hành khi làm.
- Sao lưu tự động, giám sát (trang `/health` + cảnh báo Zalo cho Super Admin khi lỗi tăng / worker ngừng), môi trường thử nghiệm tách khỏi máy chủ thật.
- Super Admin **"đăng nhập thay"** chủ đầu tư để hỗ trợ (chỉ xem, ghi nhật ký, chủ đầu tư thấy thông báo).

---

## 6. Lộ trình

| Giai đoạn | Thời gian (dự kiến) | Nội dung | Kết quả kinh doanh |
|---|---|---|---|
| **5.0 Dọn nền** | 14–16/12/2026 | Xử lý R1 (mật khẩu trong cấu hình), commit thay đổi đang dở (R3), sao lưu tự động (R7), bật AlwaysRunning (R5) | An toàn để bán |
| **5A Gói cước** | 17–31/12/2026 | Bảng gói, vòng đời Dùng thử → Ân hạn → Chỉ xem → Tạm ngưng, điểm chặn (mục 4.3), `/Manage/GoiDichVu` + VietQR, xác nhận tay, hóa đơn, nhắc gia hạn Zalo, bảng điều khiển doanh thu Super Admin, chuyển chủ đầu tư hiện có sang gói (tặng 60 ngày) | **Bắt đầu thu tiền** |
| **5B Tự phục vụ** | 01–31/01/2027 | Đăng ký `/dang-ky` + dùng thử tự động, trình khởi tạo 5 bước, `/bang-gia`, tự đối soát chuyển khoản qua webhook ngân hàng, email (R6), giới hạn theo gói + `UsageCounters`, mã giảm giá, giới thiệu chủ trạm, điều khoản & quyền riêng tư (R9) | Chủ trạm tự đăng ký – tự trả tiền, không cần Super Admin |
| **6 Vận hành** | 02–03/2027 | Excel qua Zalo/email (R4), sổ thu – chi & lãi lỗ thật, sự cố & bảo trì trụ, xếp hàng sạc, PWA nhân viên, hết hạn điểm, hạng thành viên, hóa đơn VAT điện tử cho phí TramHub, chuyển VPS | Giảm việc tay → giảm tỷ lệ rời bỏ |
| **7 POS & tăng trưởng** | 04–06/2027 | Module POS café (theo nguyên tắc đã chốt: thanh toán hỗn hợp, `IWalletService`), gọi món tại xe qua QR trụ, hóa đơn điện tử máy tính tiền, chiến dịch Zalo, khách giới thiệu khách, đối tác đổi điểm, đánh giá trạm, chương trình đại lý | Doanh thu thêm / trạm (module bán kèm) |
| **8 Mở rộng thị trường** | 07–12/2027 | OCPP 1.6J cho trụ ngoài hệ VinFast, trạng thái trụ thời gian thực, MQTT cho rửa xe IoT, API mở + webhook, nhãn trắng, báo cáo hợp nhất cho chuỗi | Bán cho chuỗi trạm, ngoài phân khúc nhượng quyền |

### Tiến độ

- **5.0 — xong 13/12/2026**
  - R1: đã xóa SĐT + mật khẩu Super Admin khỏi `appsettings.json`. **Còn việc của chủ sản phẩm:** đổi mật khẩu Super Admin trên máy chủ thật, vì mật khẩu cũ vẫn còn trong lịch sử git; nếu kho GitHub công khai thì cân nhắc xóa khỏi lịch sử.
  - R11: `VietQrBuilder` đã chuyển sang `Core/Shared/Payments`.
  - R7: kịch bản `tools/sao-luu.ps1` (BACKUP CSDL + nén `receipts`, `station-photos`, `dp-keys`, giữ 30 ngày, ghi `sao-luu.log`). Hướng dẫn lên lịch ghi ở đầu tệp.
  - R5: trang `/suc-khoe` (JSON, công khai, 503 khi mất CSDL). Cho UptimeRobot gọi 5 phút/lần, đồng thời bật IIS "AlwaysRunning" + "Preload Enabled" nếu hosting cho phép.
- **5A — xong 13/12/2026** (bản đầu, giá tạm theo mục 3.1, Super Admin đổi được ở `/Platform/GoiCuoc`)
  - Có bảng `Plans`, `Invoices`, `Payments`, `SubscriptionHistories`, `BillingSettings` (migration `GoiDichVu`, kịch bản SQL `docs/sql/2026-12-13-GoiDichVu.sql`).
  - Có vòng đời `SubscriptionRules`, điểm chặn (`SubscriptionGateFilter`, gửi phiếu, đổi quà, rửa xe, danh bạ trạm, nhập Excel qua Zalo) và tính năng theo gói (`[RequireFeature]`).
  - Có các trang `/Manage/GoiDichVu` (VietQR) và `/Platform/TongQuan`, `/Platform/HoaDon`, `/Platform/GoiCuoc`, `/Platform/ChuDauTu/Goi/{id}`.
  - Hằng ngày hệ thống tự tạo hóa đơn gia hạn (`BillingWorker`) và gửi nhắc gia hạn qua Zalo (`ZaloDailyJobs`).
  - Chủ đầu tư đang có được chuyển sang gói Chuyên nghiệp, tặng 60 ngày.
- **5B — xong 13/12/2026**
  - Tự đăng ký `/dang-ky` + dùng thử tự động, trang `/Manage/BatDau` 6 bước, `/bang-gia`, điều khoản & quyền riêng tư (bản mẫu — cần rà pháp lý).
  - Tự đối soát chuyển khoản qua webhook SePay (`/webhook/ngan-hang`), giao dịch không khớp xem ở `/Platform/HoaDon/NganHang`.
  - Email SMTP (chào mừng, thanh toán, nhắc gia hạn) — bật bằng mục `Email` trong appsettings.
  - Giới hạn gói: trạm, nhân viên, lượt AI đọc phiếu / tháng (hết lượt thì khách nhập tay); mã giảm giá; giới thiệu chủ trạm (+30 ngày cả hai bên).
  - Migration `TuPhucVu`, kịch bản SQL `docs/sql/2026-12-13-TuPhucVu.sql`.
  - **Việc của chủ sản phẩm trước khi bật:** đăng ký SePay (hoặc dịch vụ tương tự) cho tài khoản nhận tiền, đặt `Billing:WebhookApiKey`; tạo hộp thư gửi (VD Zoho/Google Workspace) và điền mục `Email`.
- **6 — xong phần chính 13/12/2026**
  - Sổ thu – chi `/Manage/SoThuChi` (chỉ chủ đầu tư, theo tháng, chi phí chung chia đều các trạm) → lãi/lỗ thật theo trạm.
  - Sự cố & bảo trì `/Manage/SuCo` (nhân viên báo theo trạm được gán; mức Cao báo Zalo chủ đầu tư; đóng sự cố có chi phí tự ghi vào sổ chi "Bảo trì").
  - Hết hạn điểm (chủ đầu tư chọn 6–36 tháng ở `/Manage/QuaTang`, mặc định không hết hạn; trừ FIFO hằng ngày qua sổ cái), báo điểm sắp hết hạn trong ví khách.
  - Hạng thành viên theo điểm tích 12 tháng: Đồng / Bạc 100 / Vàng 500 / Kim cương 1500.
  - PWA cho nhân viên (cài lên màn hình chính, trang ngoại tuyến).
  - Migration `VanHanh`, kịch bản SQL `docs/sql/2026-12-13-VanHanh.sql`.
  - **Để sau:** xếp hàng sạc, hóa đơn VAT điện tử (cần hợp đồng nhà cung cấp HĐĐT), chuyển VPS.
- **7 — xong phần POS 14/12/2026**
  - Module Bán hàng (POS) đã phát hành: thực đơn theo chuỗi / từng trạm (`/Manage/MonBan`), màn hình bán hàng cho nhân viên trên điện thoại (`/Manage/BanHang`), danh sách đơn theo ngày (tiền mặt / chuyển khoản / điểm).
  - Thanh toán hỗn hợp điểm + tiền trên 1 hóa đơn; trừ điểm phải có OTP Zalo của khách; cộng điểm khi mua (mặc định 20.000 đ = 1 điểm); hủy trong ngày tự hoàn điểm.
  - Gọi món tại xe: in QR từng trạm → khách quét, chọn món, ghi số trụ → nhân viên thấy đơn ngay, mang ra và thu tiền.
  - Migration `BanHang`, kịch bản SQL `docs/sql/2026-12-14-BanHang.sql`.
  - Khách giới thiệu khách: link `/TichDiem?gt=MÃ` trong ví khách; bạn mới được cộng điểm lần đầu ở trạm có chương trình → cả hai cùng nhận điểm (chủ đầu tư chọn 10–100 điểm ở trang Quà).
  - Đánh giá trạm 1–5 sao: chỉ khách đã sạc (phiếu xác nhận) hoặc đã mua hàng ở trạm; hiện trên trang trạm công khai (điểm trung bình từ 3 đánh giá); chủ đầu tư trả lời / ẩn ở `/Manage/DanhGia`. Migration `TangTruong`, kịch bản `docs/sql/2026-12-14-TangTruong.sql`.
  - Chiến dịch Zalo `/Manage/ChienDich` (chủ đầu tư): soạn tin ≤ 400 ký tự, chọn nhóm (tất cả · lâu chưa quay lại 30 ngày · điểm sắp hết hạn · hạng Vàng trở lên), xem trước số người nhận; chỉ gửi khách có ví ở chủ đầu tư, đã liên kết Zalo, còn trong hạn 7 ngày; tối đa 1 chiến dịch / ngày. Migration `ChienDichZalo`, kịch bản `docs/sql/2026-12-14-ChienDichZalo.sql`.
  - Sổ thu chi tính thêm doanh thu bán hàng (phần trả bằng tiền mặt + chuyển khoản; phần trả bằng điểm không tính là tiền vào).
  - Sổ thu chi cộng cả doanh thu rửa xe (lượt đang rửa / xong, trừ bật thử; chỉ phần tiền).
  - Chương trình đại lý `/Platform/DaiLy`: mã đại lý (chủ trạm nhập ở ô "Mã giới thiệu" hoặc link `/dang-ky?gt=MÃ`; Super Admin cũng gán tay được), hoa hồng mặc định 20% tiền gói chưa VAT trong 12 tháng kể từ khi gán — tự ghi khi hóa đơn trả đủ, Super Admin đánh dấu đã trả / hủy. Migration `DaiLy`, kịch bản `docs/sql/2026-12-14-DaiLy.sql`.
  - **Quán tại trạm (14/12/2026):** một trạm có nhiều quán (cà phê, quán ăn, tạp hóa…), mỗi quán là của chủ trạm hoặc của chủ khác. Chủ trạm khai báo quán ở `/Manage/Quan` và cấp tài khoản "Nhân viên quán" — nhân viên quán chỉ thấy màn hình bán hàng, đơn của quán mình (quản lý quán thêm thực đơn + đối soát). Mỗi quán có thực đơn riêng, mức cộng điểm riêng (hoặc không cộng điểm). Khách dùng chung ví điểm; trang gọi món tại xe cho khách chọn quán. Doanh thu quán của chủ khác KHÔNG vào sổ thu chi / báo cáo chuỗi của chủ trạm; đối soát hằng tháng `/Manage/DoiSoatQuan`: khách trả bằng điểm ở quán → chủ trạm trả quán, quán cộng điểm → quán trả chủ trạm. Migration `QuanTaiTram`, kịch bản `docs/sql/2026-12-14-QuanTaiTram.sql`.
  - **Liên kết điểm chủ trạm – quán:** quán chọn nhận trả bằng điểm (không giới hạn / tối đa 10–70% hóa đơn / không nhận); quà đổi điểm gắn quán (VD 1 ly cà phê) — khách thấy "Nhận tại quán…", nhân viên quán xác nhận mã ở "Xác nhận mã quà tại quán", chủ trạm trả quán số tiền đặt cho mỗi lượt; đối soát tháng có nút "Đã thanh toán – chốt tháng" lưu lại số liệu và tự ghi sổ thu chi (hủy chốt được). Migration `QuanDiemQua`, kịch bản `docs/sql/2026-12-14-QuanDiemQua.sql`.
  - **Thu tiền QR & in hóa đơn (cấu hình riêng từng quầy / quán):** chọn chuyển khoản → mã VietQR đúng số tiền còn lại (đổi theo số điểm trừ), tiền vào tài khoản của quán; in hóa đơn / phiếu tạm tính có QR / phiếu bếp khổ 58 hoặc 80 mm qua trình duyệt ra máy in nhiệt; tự in khi thu tiền, tự in phiếu bếp khi khách gọi tại xe; in thử. Migration `ThuTienVaIn`, kịch bản `docs/sql/2026-12-14-ThuTienVaIn.sql`. **Để sau:** tự xác nhận chuyển khoản (cần mỗi chủ quán đăng ký dịch vụ báo số dư như SePay), in thẳng ESC/POS qua Bluetooth không cần hộp thoại.
  - **Gọi món tại bàn (31/12/2026):** chủ quán tạo bàn, in tờ A4 mã QR riêng từng bàn (`/Manage/Ban/QuanLy`). Khách ngồi bàn quét mã, nhập tên, chọn món; điện thoại tự cập nhật "đã gửi → đang làm → mang ra", có nút Gọi nhân viên / Tính tiền. Máy tính quán mở `/Manage/Ban`: bàn nào, ai gọi món gì, kêu chuông khi có đơn mới, thu riêng từng người hoặc gộp cả bàn, chuyển bàn, bỏ món đã hết, nhân viên ghi hộ. Migration `GoiMonTaiBan`, kịch bản `docs/sql/2026-12-31-GoiMonTaiBan.sql`.
  - **Bán hàng đợt 1 (31/12/2026):** bớt món / hủy đơn phải có lý do và ghi nhật ký theo nhân viên (`/Manage/BanHang/NhatKy`), thêm món vào đơn quầy, tách hóa đơn, trả nửa tiền mặt nửa chuyển khoản, tính tiền thối, báo hết món trong ngày. Migration `SuaDonBanHang`, kịch bản `docs/sql/2026-12-31-SuaDonBanHang.sql`.
  - **Bán hàng đợt 3 (31/12/2026):** kho hàng đếm được (nhập hàng, tự trừ khi thu tiền, kiểm kho, hao hụt, báo sắp hết), giá vốn từng món, báo cáo bán hàng có lãi gộp và tải Excel. Migration `KhoGiaVonBanHang`, kịch bản `docs/sql/2026-12-31-KhoGiaVonBanHang.sql`.
  - **Bán hàng đợt 4 (31/12/2026):** tiền chuyển khoản về thì hóa đơn tự thu (SePay), hóa đơn điện tử qua SePay eInvoice, thuế suất từng món. Migration `TienVeHoaDonDienTu`, kịch bản `docs/sql/2026-12-31-TienVeHoaDonDienTu.sql`. Mới thử với SePay giả lập, chưa chạy với tài khoản thật. **Đợt sau:** định lượng nguyên liệu.
  - **Ảnh món bằng AI (02/01/2027):** thêm / sửa món chưa có ảnh thì bấm "Tạo ảnh bằng AI", AI vẽ theo tên và mô tả, máy chủ gắn logo thật của quán, xem trước rồi mới lưu. 50 ảnh / trạm / tháng (`Ai:AnhMoiTramThang`). Cần Super Admin khai "Model tạo ảnh món" ở khóa AI. Migration `AnhMonAi`, kịch bản `docs/sql/2027-01-02-AnhMonAi.sql`. Mới thử với máy chủ AI giả, chưa gọi khóa thật.
  - **Tổng quan bán hàng lúc này (02/01/2027):** đầu Trang quán hiện tiền bán hôm nay (tiền mặt / chuyển khoản), bàn có khách, đơn đang làm, tiền chưa thu và các việc cần xử lý, tự cập nhật; quầy của chủ trạm cũng có trang này. Bàn giữ "có khách" kèm giờ ngồi đến khi bấm "Dọn bàn". Migration `BanCoKhach`, kịch bản `docs/sql/2027-01-02-BanCoKhach.sql`.
  - **Chốt ca & sổ thu chi cho quán đối tác (02/01/2027):** nhân viên quán nộp tiền mặt cho quản lý quán (`/Manage/ChotCaQuan`), ghi được khoản mua đồ lấy từ tiền đang giữ; quản lý quán ghi khoản chi và xem còn lại từng tháng (`/Manage/SoChiQuan`, chủ trạm không xem được). Migration `ChotCaSoChiQuan`, kịch bản `docs/sql/2027-01-02-ChotCaSoChiQuan.sql`.
  - **Bán hàng đợt 2 (31/12/2026):** size / đường / đá / topping có giá thêm (`/Manage/MonBan/TuyChon`), ghi chú từng món, giảm giá tay có lý do và hạn mức cho nhân viên, mã giảm giá, giờ vàng, phụ thu ngày lễ (`/Manage/GiamGia`). Khách thấy trước ưu đãi và phụ thu khi gọi món. Migration `TuyChonMonGiamGia`, kịch bản `docs/sql/2026-12-31-TuyChonMonGiamGia.sql`.
  - **Còn lại của GĐ 7:** xác nhận với SePay / kế toán loại hóa đơn khởi tạo từ máy tính tiền, tự lập hóa đơn điều chỉnh / thay thế, đối tác đổi điểm (cần chốt đối tác), giới thiệu khách qua Zalo OA; đại lý chưa có trang tự xem hoa hồng (Super Admin gửi bảng kê).
- **8 — đang làm (bắt đầu 14/12/2026)**
  - API mở + webhook `/Manage/TichHop` (chủ đầu tư, gói có tính năng "API mở & webhook" — gói Chuỗi): tối đa 10 khóa API (chỉ hiện một lần, lưu băm, thu hồi có hiệu lực ngay), API chỉ đọc `/api/v1` (trạm, phiên sạc, khách & điểm, hóa đơn bán hàng; 120 lượt / phút / khóa).
  - Webhook tối đa 5 địa chỉ https: cộng điểm, đổi quà, thu tiền bán hàng, báo sự cố; ký HMAC-SHA256, gửi lại 5 lần (1 phút → 12 giờ), lỗi 50 lần liên tiếp tự tắt; chặn địa chỉ mạng nội bộ cả lúc lưu lẫn lúc kết nối; nhật ký giữ 30 ngày. Migration `TichHop`, kịch bản `docs/sql/2026-12-14-TichHop.sql`.
  - Báo cáo hợp nhất `/Manage/BaoCaoChuoi` (gói Chuyên nghiệp trở lên): mọi trạm trên một trang — sạc, dịch vụ, thu chi, lãi lỗ, tỷ lệ tích điểm, quà đã dùng, sự cố, đánh giá — kỳ 1/3/6/12 tháng, so kỳ trước, gom theo tỉnh, danh sách trạm cần chú ý (lỗ, doanh thu giảm ≥ 20%, chưa nhập Excel, ít khách tích điểm, sự cố chưa xong, đánh giá thấp), tải Excel 2 trang tính.
  - **Cần chủ sản phẩm chốt hạ tầng (VPS, tên miền phụ) trước:** OCPP 1.6J, trạng thái trụ thời gian thực, MQTT rửa xe, nhãn trắng.

### 6.1 Chỉ số theo dõi (hiện trên bảng điều khiển Super Admin từ 5A)

- Doanh thu định kỳ hằng tháng (MRR) và số trạm trả phí.
- Tỷ lệ dùng thử → trả phí (mục tiêu ≥ 30%).
- Tỷ lệ rời bỏ hằng tháng (mục tiêu ≤ 3%).
- % phiên sạc có tích điểm theo trạm (đã có) — chỉ số chứng minh giá trị cho chủ trạm.
- Chi phí AI + Zalo trên mỗi trạm so với giá gói.
- Số ngày trễ nhập Excel trung bình theo trạm.

---

## 7. Việc cần chủ sản phẩm quyết định trước khi làm 5A

1. Giá chính thức từng gói, module thêm, giảm giá theo kỳ (mục 3.1) — có thể đổi sau trong trang Super Admin.
2. Tài khoản ngân hàng nhận tiền và tên đơn vị phát hành hóa đơn (cá nhân / hộ kinh doanh / công ty) — ảnh hưởng hóa đơn VAT.
3. Ưu đãi cho chủ đầu tư đang dùng (đề xuất: tặng 60 ngày Chuyên nghiệp rồi mới tính phí).
4. Đồng ý chính sách "Chỉ xem vẫn cho khách gửi phiếu, tạm dừng đổi quà mới" (mục 3.2).
