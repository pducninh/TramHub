# Hướng dẫn nạp Firmware mẫu ESP32 – Rửa xe tự động IoT

Thư mục này chứa mã nguồn firmware mẫu [`esp32-carwash.ino`](esp32-carwash.ino) dành cho bo mạch **ESP32**, khớp 100% với giao thức HTTP Polling của máy chủ.

> Chủ trạm và thợ lắp xem các hướng dẫn này ngay trong hệ thống: **Quản lý → Rửa xe IoT → Khoang & Thiết bị → Hướng dẫn lắp tủ** (`/Manage/LapTuRuaXe`). Tệp `.ino` tải ở đó đã điền sẵn địa chỉ máy chủ và khóa kiểm chữ ký. Các trang HTML ở thư mục này được nhúng nguyên văn: sửa ở đây là trang trong hệ thống tự cập nhật sau khi triển khai.

---

## 1. Phần cứng & Đấu nối mặc định

Chọn loại bo ở dòng `#define BO_ETH01` đầu tệp: `1` = ESP32-ETH01 / WT32-ETH01 (có cổng LAN), `0` = ESP32 DevKit thường (chỉ Wi-Fi).

| Chức năng | ESP32-ETH01 | DevKit | Ghi chú |
|---|---|---|---|
| Relay 1 – xịt nước | **IO32** (in "CFG") | GPIO 26 | `RELAY_ACTIVE_LOW = true` cho module relay kích mức LOW; mạch kích mức HIGH thì đổi `false`. |
| Relay 2 – bọt tuyết | **IO33** (in "485_EN") | GPIO 25 | Mỗi máy công suất lớn một contactor riêng. |
| Relay 3 – hút bụi | **IO17** (in "TXD", KHÔNG phải TX0) | GPIO 33 | |
| Relay 4 – đèn khoang | **IO5** (in "RXD", KHÔNG phải RX0) | GPIO 32 | Tự sáng suốt lượt rửa. |
| Nút xịt nước | **IO15** – GND | GPIO 13 – GND | Nút nhấn nhả, thường mở (nên dùng nút inox chống nước IP67 phi 22, xem mục "Mua nút bấm" trong so-do-dau-noi.html). |
| Nút bọt tuyết | **IO12** – GND | GPIO 14 – GND | CẤM nối IO12 lên 3V3: bo không khởi động được. |
| Nút hút bụi | **IO2** – GND | GPIO 4 – GND | Thả nút này khi đang nạp chương trình. |
| Đèn trạng thái (`PIN_LED`) | Không có | GPIO 2 | Chớp ngắn mỗi giây: chờ cài đặt · Nháy chậm: chờ mạng · Sáng đứng: sẵn sàng · Nháy nhanh: đang rửa. |
| Dừng khẩn cấp (`PIN_ESTOP`) | **IO4** – GND | GPIO 27 – GND | Tiếp điểm NO trên nút dừng S0. S0 phải là nút nấm đỏ **có chốt, xoay để nhả**, loại 1NC + 1NO: NC cắt thẳng điện contactor, NO báo về chân này. KHÔNG dùng nút nhấn nhả. |
| Nút cài đặt (`PIN_SETUP`) | **IO14** – GND | Nút BOOT (GPIO 0) | Giữ 5 giây khi máy không rửa. |

### Khách chọn máy bằng nút

- Khai báo máy của khoang ở `/Manage/KhoangRuaXe` và máy được dùng của từng gói ở `/Manage/GoiRuaXe`.
- Khoang từ 2 máy trở lên: vào lượt chỉ đèn sáng, khách bấm nút để chạy máy; bấm nút khác để đổi, bấm lại để tạm dừng. Mỗi lúc một máy, cách nhau 0,5 giây. Thời gian chạy liên tục. Nút của máy không có trong gói không hoạt động.
- Dự phòng khi nút hỏng hoặc chưa lắp: từ bản **1.3.0**, khách chọn máy được ngay trên màn hình đếm giờ của điện thoại, máy phản ứng sau khoảng 2 giây và cần có mạng.
- Khoang 1 máy: máy tự chạy ngay, không cần nút.
- Khoang nhiều máy cần chương trình **1.2.0** trở lên; bản cũ bị máy chủ từ chối trước khi thu tiền.
- Thời gian riêng từng máy (từ bản **1.4.0**): chủ trạm chọn "Thời gian riêng từng máy" khi sửa gói, VD bọt tuyết 2 phút, xịt nước 15 phút, hút bụi 8 phút. Bo tự đếm giờ máy nào đã thật sự đóng điện; máy hết phần của mình thì tắt và nút của nó không bật lại được; mọi máy hết phần thì lượt kết thúc sớm. Lệnh START mang thêm `limits` (giây, theo bit máy); khi hỏi lệnh bo báo `X-Wash-Used: giây xịt nước,bọt tuyết,hút bụi` để điện thoại khách hiện phút còn lại từng máy. Gói từ 2 máy có giới hạn riêng mà bo còn bản cũ thì máy chủ từ chối trước khi thu tiền.

Bo ESP32-ETH01: cắm dây LAN thì dùng dây, sau 5 giây không có mạng LAN mới thử Wi-Fi. Cổng LAN đã chiếm các chân 0, 16, 18, 19, 21, 22, 23, 25, 26, 27.

### Nạp cho ESP32-ETH01 (không có USB, dùng mạch USB–TTL)

| Mạch USB–TTL | ESP32-ETH01 |
|---|---|
| TXD | RX0 |
| RXD | TX0 |
| GND | GND |
| 5V | 5V |

1. Rút điện. Gạt cầu nối chọn mức điện áp của mạch USB–TTL sang **3V3** (TX/RX của ESP32 không chịu 5V).
2. Cắm cầu nối **IO0 – GND**, rồi cắm USB và bấm Upload.
3. Nạp xong: rút USB, **tháo cầu nối IO0 – GND**, cắm lại USB để chạy.

> **An toàn điện:** Luôn điều khiển máy bơm rửa xe công suất lớn thông qua **relay trung gian + khởi động từ (contactor)** có aptomat chống giật (RCBO) riêng. Ngay khi cấp nguồn hoặc khởi động lại, ESP32 đặt `PIN_RELAY = TẮT` đầu tiên.

> Sơ đồ đấu dây có hình (bo, relay, nút bấm, mạch 220V) để in cho thợ điện: [so-do-dau-noi.html](so-do-dau-noi.html).

> Cài phần mềm, thư viện và nạp bo mới lần đầu (sơ đồ 11 bước): [huong-dan-lan-dau.html](huong-dan-lan-dau.html).

> Sửa mã rồi nạp lại cho bo đang chạy (sơ đồ từng bước, nối dây USB–TTL, xử lý lỗi): [huong-dan-nap.html](huong-dan-nap.html).

---

## 2. Cài đặt trên Arduino IDE

1. Cài gói bo mạch **esp32 by Espressif Systems** (phiên bản `3.x` trở lên, đã biên dịch với `4.0.0`) trong *Boards Manager*.
2. Cài thư viện **ArduinoJson** (phiên bản `7.x`, tác giả Benoit Blanchon) trong *Library Manager*.
3. Mở tệp `esp32-carwash.ino`, chọn bo **ESP32 Dev Module** và **Tools → Partition Scheme → Minimal SPIFFS (1.9MB APP with OTA)** (bắt buộc để cập nhật qua mạng, xem mục 6).
4. Đổi `SETUP_AP_PASSWORD` (mật khẩu Wi-Fi cài đặt, 8–63 ký tự) và ghi lại để dán trong tủ điện.
   - Các dòng `WIFI_SSID`, `WIFI_PASSWORD`, `SERVER_BASE_URL`, `DEVICE_ID`, `DEVICE_KEY` cứ **để trống**: một bản nạp dùng chung cho mọi bo, thông tin riêng nhập bằng điện thoại ở mục 3.
   - Khi chạy thật trên HTTPS, điền chứng chỉ Root CA của máy chủ (VD: ISRG Root X1 nếu dùng Let's Encrypt) vào `ROOT_CA_PEM`. Để `nullptr` thì ESP32 không kiểm tra được máy chủ thật hay giả.
5. Nạp mã và mở **Serial Monitor (115200 baud)** để xem nhật ký kết nối.

---

## 3. Cài Wi-Fi bằng điện thoại

**Lần đầu:** bo chưa có thông tin nên tự mở chế độ cài đặt. **Khi đổi Wi-Fi:** mở tủ điện, lúc máy không rửa, giữ nút cài đặt 5 giây (ESP32-ETH01: nối IO14 với GND; DevKit: nút BOOT) đến khi Wi-Fi `RuaXe-...` hiện ra.

1. Trên điện thoại, vào Wi-Fi tên `RuaXe-...`, nhập mật khẩu `SETUP_AP_PASSWORD`.
2. Trang cài đặt tự hiện. Nếu không, mở trình duyệt và vào `http://192.168.4.1` (điện thoại báo "không có Internet" thì chọn vẫn giữ kết nối).
3. Nhập Wi-Fi của trạm (dùng dây LAN thì bỏ trống). Lần đầu nhập thêm địa chỉ máy chủ, mã và khóa thiết bị (tạo ở `/Manage/KhoangRuaXe`). Chỉ đổi Wi-Fi thì để trống ô khóa.
4. Bấm **Lưu và kết nối**. Đèn sáng đứng là đã vào mạng. Khoảng 1 phút sau mà Wi-Fi `RuaXe-...` hiện lại thì tên hoặc mật khẩu chưa đúng, vào nhập lại.

- ESP32 chỉ bắt được Wi-Fi **2.4 GHz**, không dùng được mạng phải đăng nhập qua trang web.
- Trong lúc cài đặt, máy không nhận lượt rửa. Không ai thao tác 10 phút thì bo tự khởi động lại với thông tin cũ.
- Thông tin còn nguyên khi mất điện và **được ưu tiên hơn** giá trị ghi trong mã. Muốn xóa sạch: chọn *Tools → Erase All Flash Before Sketch Upload → Enabled* rồi nạp lại.
- Wi-Fi và khóa thiết bị lưu trên bo không mã hóa, nên tủ điện phải khóa. Mất bo thì đổi khóa thiết bị trên trang quản lý và đổi mật khẩu Wi-Fi của trạm.

---

## 4. Cơ chế an toàn đã tích hợp sẵn

1. **Không chạy lệnh quá hạn**: Khi nhận `START`, ESP32 kiểm tra `expires_in_sec > 0` mới đóng relay.
2. **Không chạy máy khi chưa trừ điểm**: ESP32 gửi `POST /api/v1/iot/ack` (timeout 4 giây) TRƯỚC, chỉ khi máy chủ trả `allow = true` mới đóng relay. Bị từ chối, quá hạn giữ điểm hay mất mạng thì không máy nào chạy.
3. **Mất Wi-Fi giữa chừng vẫn ngắt đúng giờ**: Đồng hồ đếm ngược chạy bằng `millis()` ngay trên ESP32 nên dù Wi-Fi rớt lúc đang rửa, máy vẫn ngắt điện đúng số giây đã mua; báo cáo `POST /api/v1/iot/done` sẽ tự gửi lại khi Wi-Fi có lại.
4. **Dừng khẩn cấp từ xa & tại chỗ**: Trong lúc rửa, ESP32 vẫn tiếp tục hỏi `/poll` định kỳ — nếu quản trị bấm **Dừng khẩn cấp** trên web, máy ngắt ngay ở nhịp kết nối kế tiếp (~2 giây).
5. **Điều khiển tách khỏi mạng**: nút bấm, dừng khẩn cấp và đồng hồ chạy ở tác vụ riêng mỗi 10 ms, mạng chậm không làm trễ việc ngắt máy.
6. **Watchdog phần cứng (15 giây)**: Nếu bo mạch treo vì nhiễu điện công suất lớn, Watchdog tự khởi động lại ESP32 và ngắt relay về trạng thái an toàn.

---

## 5. Xử lý nhanh các lỗi thường gặp trên Serial Monitor

| Thông báo | Nguyên nhân & Cách xử lý |
|---|---|
| `[POLL] 401 Unauthorized` | Sai mã / khóa thiết bị, khoang đang bị tạm ngưng, hoặc chủ đầu tư chưa được Super Admin bật module **Rửa xe IoT**. |
| `Khoang hiện Ngoại tuyến trên web` | Kiểm tra Wi-Fi, tường lửa máy chủ (cổng 80/443/5062) và địa chỉ máy chủ đã nhập. Trạm vừa đổi Wi-Fi thì cài lại theo mục 3. |
| `[START] Máy chủ không cho phép chạy` | Mạng trễ vượt quá thời gian tạm giữ điểm (mặc định 8 giây). Điểm của khách chưa bị trừ; nếu Wi-Fi trạm yếu có thể tăng `CarWash:HoldTimeoutSeconds` trong `appsettings.json`. |
| `[CẬP NHẬT] ... không cập nhật được (sig)` | Tệp không do khóa riêng của TramHub ký, hoặc tủ nạp khóa công khai khác. Kiểm `FIRMWARE_PUBLIC_KEY_PEM` trong tủ. |
| `[CẬP NHẬT] ... (space)` | Tủ nạp với bảng phân vùng không có OTA. Nạp dây lại một lần với **Minimal SPIFFS (1.9MB APP with OTA)**. |

---

## 6. Cập nhật chương trình qua mạng (từ bản 1.5.0)

Không phải đến từng trạm để nạp dây: Super Admin tải bản mới lên trang **Chương trình tủ** (`/Platform/ChuongTrinhRuaXe`), các tủ tự tải về.

**Chuẩn bị một lần**
1. Trên máy của bạn (KHÔNG phải máy chủ): `.\tools\ky-chuong-trinh.ps1 -TaoKhoa`. Lệnh tạo thư mục `%USERPROFILE%\TramHub-khoa-ky` gồm `khoa-rieng.pem` (giữ bí mật, sao lưu ra USB riêng) và `khoa-cong-khai.pem`.
2. Dán khóa công khai vào `CarWash:FirmwarePublicKeyPem` trong `appsettings.Production.json` của máy chủ (lệnh in sẵn dòng cần dán), khởi động lại ứng dụng.
3. Dán khóa công khai vào `FIRMWARE_PUBLIC_KEY_PEM` trong `esp32-carwash.ino`, chọn Partition Scheme **Minimal SPIFFS (1.9MB APP with OTA)**, nạp dây **một lần** cho từng tủ.

**Mỗi lần ra bản mới**
1. Tăng `FIRMWARE_VERSION` (VD `1.5.0` → `1.5.1`).
2. Arduino IDE: **Sketch → Export Compiled Binary**, lấy tệp `esp32-carwash.ino.bin` (không lấy `.bootloader`, `.partitions`, `.merged`).
3. Ký: `.\tools\ky-chuong-trinh.ps1 -Tep "đường-dẫn\esp32-carwash.ino.bin"` → có thêm tệp `.sig`.
4. Trang **Chương trình tủ**: tải lên `.bin` + `.sig`, nhập đúng phiên bản. Máy chủ từ chối nếu chữ ký sai.
5. Bấm **Thử nghiệm** với mã 1–2 tủ, chờ các tủ đó lên bản mới và chạy thử một lượt rửa. Ổn thì bấm **Phát hành** cho mọi tủ.

**Tủ cập nhật thế nào cho an toàn**
- Chỉ tải khi tủ **đã nghỉ 2 phút** (không đang rửa, không vừa rửa xong, nút dừng không bị nhấn). Khách mua lượt đúng lúc tủ đang tải (khoảng 10–60 giây) thì lệnh bật máy quá hạn: điểm tự trả, tiền SePay giữ 2 giờ để bấm "Bật máy" lại.
- Ghi vào vùng chương trình còn lại; bản đang chạy không bị đụng tới. Trước khi chuyển sang bản mới, tủ kiểm đủ 3 lớp: **kích thước · SHA-256 · chữ ký**. Sai bất kỳ lớp nào thì bỏ, vẫn chạy bản cũ, báo lỗi về trang Chương trình tủ và 1 giờ sau mới thử lại.
- Bản mới phải hỏi được máy chủ trong 5 phút, không thì tủ tự quay về bản cũ (cần lõi Arduino bật tính năng quay về — rollback; nếu không bật, tủ vẫn chạy bản mới và nạp dây khi cần).
- Không bao giờ hạ cấp: tủ chỉ nhận bản mới hơn bản đang chạy. Muốn rút một bản lỗi: bấm **Ngừng**, rồi phát hành bản sửa với số phiên bản cao hơn.
- Mất khóa riêng: tạo cặp khóa mới và nạp dây lại từng tủ. Lộ khóa riêng: làm như mất khóa, càng sớm càng tốt.
