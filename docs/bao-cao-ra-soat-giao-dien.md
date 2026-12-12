# Báo cáo rà soát và nâng cấp giao diện TramHub

Ngày rà soát: 11/12/2026

## 1. Tóm tắt

Giao diện hiện đã có nền mobile-first tốt cho luồng khách, Zalo In-App Browser và trang công khai. Màu sắc, nhận diện thương hiệu, khoảng cách, nút điều hướng và bố cục trạm đã khá nhất quán.

Tình trạng tổng thể:

- Build solution: **đạt**, 0 warning / 0 error.
- Kiểm thử: **255/255 test đạt**.
- Trang công khai và trang tích điểm 390 px: **không phát hiện cuộn ngang**.
- Trang công khai có hai nút chính rõ ràng và tìm trạm được ưu tiên phía trên.
- Giao diện quản trị đã dùng Bootstrap 5, bảng có `table-responsive`, menu theo vai trò và gói dịch vụ.
- Điểm cần nâng cấp chủ yếu là chuẩn hóa trạng thái loading, mobile cho bảng quản trị, chuẩn trải nghiệm bàn phím, accessibility và thống nhất các mẫu nút.

Không thực hiện chỉnh sửa giao diện trong lần rà soát này.
Sau lần rà soát, đã triển khai nhóm nâng cấp P0/P1 ban đầu: chống gửi trùng, loading tìm trạm, nút xóa bộ lọc, thẻ mobile cho phiếu/phiên nhân viên, OTP hỗ trợ chỉ nhập số và đếm ngược gửi lại, flash có aria-live.

## 2. Phạm vi đã kiểm tra

### Công khai

- [Trang chủ](/src/TramHub.Web/Views/Home/Index.cshtml)
- [Layout công khai](/src/TramHub.Web/Views/Shared/_LayoutSite.cshtml)
- [Bộ tìm trạm](/src/TramHub.Web/Views/Shared/Site/_TramFinder.cshtml)
- [Trang chi tiết trạm](/src/TramHub.Web/Views/TimTram/ChiTiet.cshtml)
- [CSS dùng chung](/src/TramHub.Web/wwwroot/css/site.css)
- [Tương tác tìm trạm](/src/TramHub.Web/wwwroot/js/tram-finder.js)

### Khách hàng và Zalo

- [Gửi phiếu tích điểm](/src/TramHub.Web/Views/TichDiem/Index.cshtml)
- [Ví điểm khách](/src/TramHub.Web/Views/Khach/Index.cshtml)
- [Đăng nhập khách](/src/TramHub.Web/Views/Khach/DangNhap.cshtml)
- [Đăng nhập/OTP Zalo](/src/TramHub.Web/Views/Khach/DangNhapOtp.cshtml)
- [Layout Zalo App](/src/TramHub.Web/Views/Shared/_LayoutZaloApp.cshtml)
- [Tích điểm trong Zalo](/src/TramHub.Web/Views/ZaloApp/TichDiem.cshtml)
- [Đổi quà trong Zalo](/src/TramHub.Web/Views/ZaloApp/Rewards.cshtml)
- [Rửa xe trong Zalo](/src/TramHub.Web/Views/ZaloApp/CarWash.cshtml)
- [JavaScript Zalo App](/src/TramHub.Web/wwwroot/js/zalo-app.js)

### Quản trị

- [Layout quản trị](/src/TramHub.Web/Views/Shared/_Layout.cshtml)
- [Tổng quan](/src/TramHub.Web/Areas/Manage/Views/Home/Index.cshtml)
- [Phiếu tích điểm](/src/TramHub.Web/Areas/Manage/Views/PhieuTichDiem/Index.cshtml)
- [Phiên sạc](/src/TramHub.Web/Areas/Manage/Views/PhienSac/Index.cshtml)
- [Thống kê sạc](/src/TramHub.Web/Areas/Manage/Views/ThongKeSac/Index.cshtml)

## 3. Kết quả trực quan

Đã kiểm tra bằng trình duyệt ở khung 390 px:

- Trang chủ không cuộn ngang.
- Hero rõ nội dung, có hai nút hành động dễ chạm.
- Bộ tìm trạm chuyển sang danh sách/bản đồ đúng theo mobile.
- Trang gửi phiếu dùng ô SĐT và vùng chọn ảnh lớn.
- Trang chi tiết trạm hiển thị hình, dịch vụ, nút Zalo OA và bản đồ có thứ tự hợp lý.

Một số tài nguyên báo 404 trong console của môi trường phát triển. Cần xác nhận riêng là favicon, tài nguyên tĩnh thiếu hay tile bản đồ; không được kết luận đây là lỗi nghiệp vụ khi chưa kiểm tra URL cụ thể.

## 4. Danh mục chỉnh sửa

### P0 – Cần ưu tiên trước khi vận hành rộng

1. **Chuẩn hóa luồng gửi phiếu thành một việc chính**
   - Hiện trang gửi phiếu đặt SĐT, ảnh và nút gửi theo thứ tự tốt, nhưng chưa tách nổi bước 1/bước 2/bước 3.
   - Nâng cấp: thêm tiêu đề bước ngắn, trạng thái “Chưa chọn ảnh / Đang đọc ảnh / Cần sửa dữ liệu”; sau gửi nên đưa khách thẳng đến kết quả và không lặp ô nhập.

2. **Chặn bấm đúp đáng tin cậy**
   - [site.js](/src/TramHub.Web/wwwroot/js/site.js) khóa nút theo `data-loading`, nhưng nhấn Enter hoặc gửi form bởi nhiều cơ chế có thể chưa nhất quán.
   - Nâng cấp: chặn submit kép ở cấp form, vô hiệu hóa toàn bộ action trong form và phục hồi khi phản hồi validation client thất bại.

3. **Nâng cấp mobile cho trang nhân viên**
   - Các danh sách lớn vẫn chủ yếu là bảng và bảng cuộn ngang, ví dụ [Phiếu tích điểm](/src/TramHub.Web/Areas/Manage/Views/PhieuTichDiem/Index.cshtml) và [Phiên sạc](/src/TramHub.Web/Areas/Manage/Views/PhienSac/Index.cshtml).
   - Màn hình 360–414 px cần chuyển sang thẻ dọc cho nhân viên xử lý phiếu/mã, không bắt nhân viên lướt bảng nhiều cột.

4. **Chuẩn hóa lỗi và trạng thái trống**
   - Một số trang dùng alert mặc định, một số dùng card trống riêng.
   - Nâng cấp: thống nhất ba mẫu: tải dữ liệu, không có dữ liệu, lỗi thao tác; mọi lỗi cần nói rõ hành động khách cần làm tiếp.

### P1 – Nâng cao trải nghiệm và tốc độ sử dụng

5. **Thêm trạng thái loading cho bộ tìm trạm**
   - [tram-finder.js](/src/TramHub.Web/wwwroot/js/tram-finder.js) có fade và cập nhật trạng thái, nhưng trên mobile chưa có skeleton hoặc trạng thái giữ vị trí.
   - Nâng cấp: thêm skeleton cho danh sách và bản đồ, báo rõ “Đang tìm trạm…” thay chỉ đổi độ mờ.

6. **Cải thiện bộ lọc tìm trạm trên mobile**
   - Các chip hiện có thể xuống nhiều dòng và không có nút xóa bộ lọc nhanh.
   - Nâng cấp: thêm hàng bộ lọc cuộn ngang có mục “Xóa lọc”, giữ tỉnh/thành và số trạm phù hợp luôn thấy.

7. **Thống nhất kích thước nút và thứ tự hành động**
   - Một số trang dùng `btn-lg`, một số dùng `btn-sm` cho hành động chính.
   - Nâng cấp: trang khách chỉ một nút chính; trang quản trị/nhân viên đặt hành động xử lý chính nổi bật, hành động phụ kiểu outline.

8. **Cải thiện OTP và đăng nhập**
   - Nên tự động gửi OTP sang ô 6 số khi paste, hỗ trợ `type=password` cho mật khẩu và hiển thị nút gửi lại có đếm ngược.
   - Ẩn hoặc khóa nút gửi lại khi đang chờ theo thời gian thực; không để khách bấm nhiều lần.

9. **Cải thiện Zalo Rewards**
   - Tab “Đổi quà/Gọi món” đã có cơ sở tốt; cần kiểm tra lại chu kỳ đổi quà và tên CTA để tránh nhầm với gọi món POS chưa phát hành.
   - Nâng cấp: hiển thị phân biệt rõ “Quà sạc” và “Gọi món” nếu POS đã mở, không cho khách hiểu đây là tính năng đang hoạt động khi chưa phát hành.

10. **Cải thiện trang rửa xe**
   - Luồng [CarWash.cshtml](/src/TramHub.Web/Views/ZaloApp/CarWash.cshtml) phức tạp: chọn khoang, gói, thanh toán, trạng thái thiết bị, countdown.
   - Nâng cấp: chuyển từng bước sang wizard 3 bước, khóa bước kế tiếp khi chưa chọn khoang/gói, và giữ một nút chính ở cuối màn hình.

### P2 – Accessibility và hoàn thiện thương hiệu

11. **Kiểm tra lại accessibility**
   - Cần audit bằng Lighthouse/axe cho tên nút, nhãn form, focus, màu tương phản và thứ tự tab.
   - Một số icon-only button cần `aria-label` đầy đủ, đặc biệt menu và chia sẻ.

12. **Loại bỏ hoặc thay style nội tuyến**
   - Một số chiều cao, QR, progress và card dùng inline style.
   - Nâng cấp: gom vào CSS theo component để dễ thiết kế responsive và đồng nhất dark/high contrast sau này.

13. **Thêm trạng thái focus/focus-visible**
   - Chip và một số nút custom đã có focus riêng; nên audit tất cả input, link, tab và dropdown.
   - Màu focus cần rõ trên nền xanh và nền trắng.

14. **Tối ưu trang nặng**
   - Leaflet, Bootstrap Icons CDN, ảnh trạm và QR có thể ảnh hưởng mạng 4G.
   - Nâng cấp: preconnect CDN, lazy-load bản đồ/ảnh dưới fold, dùng bản vector local cho icon nếu CDN không ổn định.

15. **Chuẩn hóa thông báo flash**
   - Hiện [\_Flash.cshtml](/src/TramHub.Web/Views/Shared/_Flash.cshtml) có thể chưa đóng vai trò trạng thái giao diện.
   - Nâng cấp: thống nhất màu, thời gian tự đóng, vùng `aria-live` và nút đóng.

## 5. Lộ trình đề xuất

### Đợt 1 – Ổn định mobile khách hàng

- Chuẩn hóa form gửi phiếu.
- Chặn submit kép.
- Hoàn thiện OTP.
- Chuẩn hóa trạng thái loading/error/empty.
- Kiểm tra 360, 390, 414 px.

### Đợt 2 – Chuẩn hóa nhân viên

- Chuyển danh sách phiếu sang thẻ mobile.
- Chuyển phiên sạc và mã khuyến mãi sang card trên điện thoại.
- Giữ bảng desktop bằng `table-responsive`.
- Thêm CTA bấm 44 px.

### Đợt 3 – Hoàn thiện Zalo và rửa xe

- Wizard tích điểm/đổi quà/rửa xe.
- Kiểm tra Safe Area iOS và thanh điều hướng dưới.
- Kiểm tra WebView Zalo, iOS và Android.
- Kiểm tra luồng không đăng nhập và luồng đã xác minh.

### Đợt 4 – QA/accessibility/performance

- Lighthouse mobile.
- Axe hoặc kiểm tra tương đương.
- Kiểm tra cuộn ngang và mục tiêu chạm.
- Kiểm tra 4G yếu và ảnh nặng.
- Kiểm tra 404 tài nguyên và ảnh trạm.

## 6. Tiêu chí nghiệm thu

Giao diện được xem là đạt khi:

- Không cuộn ngang ở 360, 390 và 414 px.
- Tất cả nút chính cao ít nhất 44 px và có tên hành động rõ.
- Mỗi màn hình khách hàng chỉ có tối đa một nút chính.
- Không có nút bấm đúp tạo hai phiếu/mã/lượt rửa.
- Lỗi trả về cho khách bằng câu lệnh tiếp theo, không lộ exception.
- OTP không cho gửi lại liên tục.
- Danh sách phiếu/mã/thông tin trạm dễ xử lý bằng thẻ trên điện thoại.
- Không còn 404 tài nguyên nội bộ.
- Build/255 test xanh sau mỗi đợt chỉnh sửa.

