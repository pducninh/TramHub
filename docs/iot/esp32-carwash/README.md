# Hướng dẫn nạp Firmware mẫu ESP32 – Rửa xe tự động IoT

Thư mục này chứa mã nguồn firmware mẫu [`esp32-carwash.ino`](esp32-carwash.ino) dành cho bo mạch **ESP32**, khớp 100% với giao thức HTTP Polling của máy chủ.

---

## 1. Phần cứng & Đấu nối mặc định

| Chân ESP32 | Chức năng | Ghi chú |
|---|---|---|
| **GPIO 26** (`PIN_RELAY`) | Điều khiển Relay / Contactor bơm rửa xe | Mặc định `RELAY_ACTIVE_LOW = true` (phù hợp module relay cách ly quang 5V phổ biến). Nếu mạch kích mức HIGH thì đổi sang `false`. |
| **GPIO 2** (`PIN_LED`) | LED trạng thái trên bo | Nháy chậm: chờ Wi-Fi · Sáng đứng: trực tuyến sẵn sàng · Nháy nhanh: máy đang rửa. |
| **GPIO 27** (`PIN_ESTOP`) | Nút dừng khẩn cấp vật lý (tùy chọn) | Nối công tắc thường mở (NO) giữa GPIO 27 và GND. Nhấn sẽ ngắt relay ngay lập tức và báo về máy chủ. |

> **An toàn điện:** Luôn điều khiển máy bơm rửa xe công suất lớn thông qua **relay trung gian + khởi động từ (contactor)** có aptomat chống giật (RCBO) riêng. Ngay khi cấp nguồn hoặc khởi động lại, ESP32 đặt `PIN_RELAY = TẮT` đầu tiên.

---

## 2. Cài đặt trên Arduino IDE

1. Cài gói bo mạch **esp32 by Espressif Systems** (phiên bản `3.x`) trong *Boards Manager*.
2. Cài thư viện **ArduinoJson** (phiên bản `7.x`, tác giả Benoit Blanchon) trong *Library Manager*.
3. Mở tệp `esp32-carwash.ino`, chọn bo **ESP32 Dev Module**.
4. Sửa 5 dòng cấu hình đầu tệp:
   ```cpp
   const char* WIFI_SSID       = "TEN_WIFI_TRAM";
   const char* WIFI_PASSWORD   = "MAT_KHAU_WIFI";
   const char* SERVER_BASE_URL = "https://ten-mien-cua-ban.vn"; // hoặc http://192.168.1.x:5062 khi thử LAN
   const char* DEVICE_ID       = "CW-01";                       // Mã thiết bị tạo ở /Manage/KhoangRuaXe
   const char* DEVICE_KEY      = "khoa-bi-mat-48-ky-tu";        // Khóa hiện 1 lần khi tạo / đổi khóa
   ```
   - Khi triển khai chạy thật trên HTTPS, nên điền chứng chỉ Root CA (VD: ISRG Root X1 của Let's Encrypt) vào hằng số `ROOT_CA_PEM` để xác thực TLS chặt chẽ.
5. Nạp mã và mở **Serial Monitor (115200 baud)** để xem nhật ký kết nối.

---

## 3. Cơ chế an toàn đã tích hợp sẵn

1. **Không chạy lệnh quá hạn**: Khi nhận `START`, ESP32 kiểm tra `expires_in_sec > 0` mới đóng relay.
2. **Không chạy máy khi chưa trừ điểm**: Ngay sau khi đóng relay, ESP32 gửi `POST /api/v1/iot/ack` (timeout 4 giây). Nếu máy chủ trả `allow = false` (quá hạn giữ điểm 8 giây) hoặc mất mạng, ESP32 **ngắt relay ngay lập tức**.
3. **Mất Wi-Fi giữa chừng vẫn ngắt đúng giờ**: Đồng hồ đếm ngược chạy bằng `millis()` ngay trên ESP32 nên dù Wi-Fi rớt lúc đang rửa, máy vẫn ngắt điện đúng số giây đã mua; báo cáo `POST /api/v1/iot/done` sẽ tự gửi lại khi Wi-Fi có lại.
4. **Dừng khẩn cấp từ xa & tại chỗ**: Trong lúc rửa, ESP32 vẫn tiếp tục hỏi `/poll` định kỳ — nếu quản trị bấm **Dừng khẩn cấp** trên web, máy ngắt ngay ở nhịp kết nối kế tiếp (~2 giây).
5. **Watchdog phần cứng (15 giây)**: Nếu bo mạch treo vì nhiễu điện công suất lớn, Watchdog tự khởi động lại ESP32 và ngắt relay về trạng thái an toàn.

---

## 4. Xử lý nhanh các lỗi thường gặp trên Serial Monitor

| Thông báo | Nguyên nhân & Cách xử lý |
|---|---|
| `[POLL] 401 Unauthorized` | Sai `DEVICE_ID` / `DEVICE_KEY`, khoang đang bị tạm ngưng, hoặc chủ đầu tư chưa được Super Admin bật module **Rửa xe IoT**. |
| `Khoang hiện Ngoại tuyến trên web` | Kiểm tra Wi-Fi, tường lửa máy chủ (cổng 80/443/5062) và địa chỉ `SERVER_BASE_URL` (không có dấu `/` cuối). |
| `[START] Server không cho phép chạy -> ĐÃ NGẮT RELAY` | Mạng trễ vượt quá thời gian tạm giữ điểm (mặc định 8 giây). Điểm của khách chưa bị trừ; nếu Wi-Fi trạm yếu có thể tăng `CarWash:HoldTimeoutSeconds` trong `appsettings.json`. |
