/*
 * Bộ điều khiển rửa xe tự động IoT cho ESP32 (HTTP Polling)
 * Khớp 100% API của hệ thống:
 *   - GET  /api/v1/iot/poll  (heartbeat + nhận lệnh START / STOP / IDLE)
 *   - POST /api/v1/iot/ack   (xác nhận đã đóng relay → chờ server duyệt allow=true)
 *   - POST /api/v1/iot/done  (báo kết thúc chu trình hoặc đã dừng khẩn cấp)
 *   - GET  /api/v1/iot/firmware/{id} (từ 1.5.0: tải bản chương trình mới khi máy chủ mời — xem mục CẬP NHẬT TỪ XA)
 *
 * Thư viện cần cài trong Arduino IDE (Library Manager):
 *   - ArduinoJson (v7.x của Benoit Blanchon)
 * Board: ESP32 Dev Module (esp32 by Espressif Systems >= 3.x)
 * Partition Scheme: "Minimal SPIFFS (1.9MB APP with OTA)" — BẮT BUỘC để cập nhật từ xa (cần hai vùng chương trình)
 * Mạng: cắm dây LAN (bo ESP32-ETH01) hoặc Wi-Fi; có dây LAN thì ưu tiên dây
 */

#include <Arduino.h>
#include <WiFi.h>
#include <WiFiClient.h>
#include <WiFiClientSecure.h>
#include <HTTPClient.h>
#include <ETH.h>
#include <WebServer.h>
#include <DNSServer.h>
#include <Preferences.h>
#include <ArduinoJson.h>
#include <esp_idf_version.h>
#include <esp_task_wdt.h>
#include <esp_ota_ops.h>
#include <Update.h>
#include <psa/crypto.h>
#include <mbedtls/version.h>
#include <mbedtls/pk.h>
#include <mbedtls/base64.h>

// ======================== LOẠI BO ========================
// 1 = ESP32-ETH01 / WT32-ETH01 (có cổng mạng LAN) · 0 = ESP32 DevKit thường (chỉ Wi-Fi)
#define BO_ETH01 1

// ======================== CẤU HÌNH ========================
// Cách thường dùng: ĐỂ TRỐNG 5 dòng dưới, nạp một bản chung cho mọi bo rồi cài bằng điện thoại (xem README mục 3).
// Nếu điền sẵn thì đây chỉ là giá trị ban đầu: thông tin đã lưu bằng điện thoại luôn được ưu tiên.
const char* WIFI_SSID       = "TEN_WIFI";
const char* WIFI_PASSWORD   = "MAT_KHAU_WIFI";
const char* SERVER_BASE_URL = "https://tramhub.vn";  // VD thử LAN: "http://192.168.1.10:5062" · chạy thật: "https://ten-mien-cua-ban.vn"
const char* DEVICE_ID       = "CW-LDO-01";  // Lấy ở Quản lý -> Rửa xe IoT -> Khoang & Thiết bị
const char* DEVICE_KEY      = "DAN_KHOA_BI_MAT_48_KY_TU_VAO_DAY";  // Khóa hiện 1 lần khi tạo / đổi khóa

// Mật khẩu của Wi-Fi tạm do ESP32 phát khi cài đặt (8-63 ký tự). NÊN ĐỔI trước khi nạp.
const char* SETUP_AP_PASSWORD = "caidat-ruaxe";

const char* FIRMWARE_VERSION = "1.5.0";

// Khóa công khai kiểm chữ ký bản cập nhật từ xa (tạo bằng tools/ky-chuong-trinh.ps1 -TaoKhoa, dán nguyên văn tệp
// khoa-cong-khai.pem). Để nullptr = KHÔNG nhận cập nhật từ xa. Chỉ bản có chữ ký đúng khóa riêng tương ứng mới được ghi,
// nên dù máy chủ hay đường truyền bị giả mạo cũng không nạp được chương trình lạ vào tủ.
// VD:
// const char* FIRMWARE_PUBLIC_KEY_PEM =
//   "-----BEGIN PUBLIC KEY-----\n"
//   "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE....................................\n"
//   "................................................................==\n"
//   "-----END PUBLIC KEY-----\n";
const char* FIRMWARE_PUBLIC_KEY_PEM = nullptr;

// Chứng chỉ Root CA cho HTTPS sản xuất (để nullptr chỉ dùng khi thử nghiệm nội bộ).
// Nên dán chứng chỉ Root CA (VD: ISRG Root X1 của Let's Encrypt) khi triển khai thực tế.
const char* ROOT_CA_PEM     = nullptr;

// ======================== CHÂN PHẦN CỨNG ========================
constexpr bool    RELAY_ACTIVE_LOW = true; // Đa số mạch relay quang 5V kích mức LOW (đổi false nếu kích mức HIGH)
#if BO_ETH01
// Cổng LAN đã chiếm chân 0, 16, 18, 19, 21, 22, 23, 25, 26, 27: KHÔNG dùng cho việc khác
// Relay theo thứ tự: xịt nước (chân in "CFG"), bọt tuyết ("485_EN"), hút bụi ("TXD"), đèn khoang ("RXD")
constexpr uint8_t PIN_RELAYS[4]    = { 32, 33, 17, 5 };
// Nút chọn máy, mỗi nút nối chân với GND: xịt nước, bọt tuyết, hút bụi. KHÔNG kéo chân IO12 lên 3V3 (bo sẽ không khởi động)
constexpr uint8_t PIN_BUTTONS[3]   = { 15, 12, 2 };
constexpr int8_t  PIN_LED          = -1;   // Không có đèn trạng thái trên bo này
constexpr uint8_t PIN_ESTOP        = 4;    // Chân IO4: nút dừng khẩn cấp, nối với GND (tùy chọn)
constexpr uint8_t PIN_SETUP        = 14;   // Chân IO14: nối với GND 5 giây để mở cài đặt bằng điện thoại
#else
constexpr uint8_t PIN_RELAYS[4]    = { 26, 25, 33, 32 }; // Xịt nước, bọt tuyết, hút bụi, đèn khoang
constexpr uint8_t PIN_BUTTONS[3]   = { 13, 14, 4 };      // Nút chọn máy, nối với GND
constexpr int8_t  PIN_LED          = 2;    // LED trạng thái trên bo ESP32
constexpr uint8_t PIN_ESTOP        = 27;   // Nút dừng khẩn cấp vật lý, nối với GND (tùy chọn)
constexpr uint8_t PIN_SETUP        = 0;    // Nút BOOT trên bo: giữ 5 giây (sau khi đã cấp nguồn) để mở cài đặt
#endif

// ======================== THAM SỐ AN TOÀN ========================
constexpr uint32_t DEFAULT_POLL_MS   = 2000;  // Chu kỳ hỏi lệnh mặc định (server có thể điều chỉnh qua poll_ms)
constexpr uint32_t HTTP_TIMEOUT_MS   = 4000;  // Timeout HTTP ngắn để kịp cửa sổ ACK
constexpr uint32_t MAX_DURATION_SEC  = 3600;  // Giới hạn an toàn tối đa 60 phút
constexpr uint32_t WIFI_RETRY_MS     = 15000; // Đủ lâu cho bộ phát chậm cấp địa chỉ mạng
constexpr uint32_t LAN_WAIT_MS       = 5000;  // Chờ dây LAN có mạng trước khi thử Wi-Fi
constexpr uint32_t SETUP_HOLD_MS     = 5000;   // Giữ nút cài đặt bao lâu thì vào chế độ cài đặt
constexpr uint32_t SETUP_TIMEOUT_MS  = 600000; // Không ai thao tác 10 phút thì thoát chế độ cài đặt
constexpr uint32_t FIRST_CONNECT_MS  = 60000;  // Vừa lưu mà 60 giây chưa vào được mạng thì mở lại trang cài đặt
constexpr uint32_t SWITCH_DELAY_MS   = 500;   // Nghỉ giữa hai máy khi khách đổi máy, tránh hai máy cùng đóng
constexpr uint32_t DEBOUNCE_MS       = 50;    // Nút phải giữ yên chừng này mới tính (chống nhiễu do contactor)
constexpr uint32_t WDT_TIMEOUT_SEC   = 15;    // Watchdog tự khởi động lại nếu treo mạch
constexpr uint32_t OTA_IDLE_MS       = 120000;  // Chỉ cập nhật khi tủ đã nghỉ 2 phút (không ai vừa rửa xong)
constexpr uint32_t OTA_RETRY_MS      = 3600000; // Bản vừa lỗi: 1 giờ sau mới thử lại
constexpr uint32_t OTA_VERIFY_MS     = 300000;  // Bản mới phải hỏi được máy chủ trong 5 phút, không thì quay về bản cũ
constexpr uint32_t OTA_READ_TIMEOUT_MS = 15000; // Mạng đứng quá lâu khi đang tải thì bỏ

// ======================== TRẠNG THÁI CHẠY ========================
enum class WashState {
  Idle,
  Washing,
};

WashState currentState   = WashState::Idle;
String    activeSession  = "";

// Tác vụ điều khiển (controlTask) là nơi DUY NHẤT đóng ngắt relay; chạy riêng nên nút bấm,
// dừng khẩn cấp và hết giờ vẫn đúng khi mạng chậm. Vòng lặp chính chỉ đọc / ghi qua khóa washMux.
enum class WashEnd : uint8_t { None, Timeout, Estop, Remote };
constexpr uint8_t MASK_LIGHT    = 8;   // Bit đèn khoang; bit 0-2 là các máy khách chọn
constexpr uint8_t MACHINE_COUNT = 3;
const char* const MACHINE_NAMES[MACHINE_COUNT] = { "xịt nước", "bọt tuyết", "hút bụi" };

struct WashRun {
  bool     active     = false;
  uint8_t  outputs    = 0;
  bool     choose     = false;
  int8_t   machine    = -1;    // Máy đang chọn, -1 = không máy nào
  uint32_t startMs    = 0;
  uint32_t durationMs = 0;
  uint32_t switchMs   = 0;     // Lúc đổi máy gần nhất
  uint32_t elapsedMs  = 0;
  uint32_t limitMs[MACHINE_COUNT] = {0, 0, 0};  // Phần thời gian riêng từng máy, 0 = không giới hạn riêng
  uint32_t usedMs[MACHINE_COUNT]  = {0, 0, 0};  // Thời gian từng máy đã thật sự đóng điện
  uint32_t tickMs     = 0;
  WashEnd  end        = WashEnd::None;
};
WashRun      run;
portMUX_TYPE washMux = portMUX_INITIALIZER_UNLOCKED;

struct Button {
  bool     pressed   = false;  // Trạng thái đã lọc nhiễu
  bool     lastRead  = false;
  uint32_t changedMs = 0;
};

// Hàng đợi báo /done khi Wi-Fi tạm rớt đúng lúc máy rửa xong
bool      pendingDoneReport = false;
String    pendingDoneSession = "";
bool      pendingDoneOk     = true;
uint32_t  pendingDoneSec    = 0;
String    pendingDoneReason = "";

// Cấu hình đang dùng (đọc từ bộ nhớ của bo, còn nguyên khi mất điện)
struct DeviceConfig {
  String ssid, password, server, deviceId, deviceKey;
};
DeviceConfig cfg;
bool      configJustSaved = false;  // Vừa lưu, chưa kết nối được lần nào

// Chế độ cài đặt bằng điện thoại
WebServer setupServer(80);
DNSServer setupDns;
bool      setupMode       = false;
uint32_t  setupActivityMs = 0;
uint32_t  restartAtMs     = 0;
uint32_t  setupHoldMs     = 0;
String    setupMessage    = "";
String    wifiOptions     = "";

uint32_t  pollIntervalMs  = DEFAULT_POLL_MS;
uint32_t  lastPollMs      = 0;
int       lastSelectSeq   = 0;  // Lệnh chọn máy từ điện thoại đã làm gần nhất trong lượt này
uint32_t  lastWashEndMs   = 0;  // Lúc lượt rửa gần nhất kết thúc (cập nhật từ xa chờ tủ nghỉ đủ lâu)

// Bản cập nhật máy chủ đang mời (chỉ nhận khi tủ nghỉ; lần hỏi nào không mời thì bỏ)
struct OtaOffer {
  bool     ready = false;
  String   version;
  String   url;
  uint32_t size = 0;
  String   sha256;
  String   sig;
};
OtaOffer  otaOffer;
String    otaFailedVersion = "";  // Bản vừa cập nhật lỗi, chờ OTA_RETRY_MS mới thử lại
uint32_t  otaFailedMs      = 0;
String    otaErrorReport   = "";  // Gửi kèm lần hỏi kế tiếp (header X-Ota-Error, chỉ chữ không dấu) rồi xóa
bool      firmwareConfirmed = false;
uint32_t  lastWifiCheckMs = 0;
uint32_t  lastLedToggleMs = 0;
bool      ledState        = false;

// ======================== MẠNG ========================
bool lanConnected() {
#if BO_ETH01
  return ETH.hasIP();
#else
  return false;
#endif
}

bool networkConnected() {
  return lanConnected() || WiFi.status() == WL_CONNECTED;
}

// ======================== HÀM ĐIỀU KHIỂN PHẦN CỨNG ========================
void writeRelay(uint8_t index, bool on) {
  digitalWrite(PIN_RELAYS[index], on != RELAY_ACTIVE_LOW ? HIGH : LOW);
}

void setLed(bool on) {
  if (PIN_LED >= 0) digitalWrite(PIN_LED, on ? HIGH : LOW);
}

// Trả về true đúng một lần khi nút vừa được nhấn xuống
bool updateButton(Button& b, uint8_t pin, uint32_t now) {
  bool raw = digitalRead(pin) == LOW;
  if (raw != b.lastRead) {
    b.lastRead = raw;
    b.changedMs = now;
  }
  if (raw == b.pressed || now - b.changedMs < DEBOUNCE_MS) return false;
  b.pressed = raw;
  return raw;
}

// Gọi trong khóa washMux. Máy đã dùng hết phần thời gian riêng (máy không giới hạn riêng thì không bao giờ hết)
bool machineSpent(int8_t i) {
  return run.limitMs[i] > 0 && run.usedMs[i] >= run.limitMs[i];
}

// Gọi trong khóa washMux. Mọi máy của gói đều đã hết phần riêng -> kết thúc lượt sớm
bool allMachinesSpent() {
  bool any = false;
  for (uint8_t i = 0; i < MACHINE_COUNT; i++) {
    if (!(run.outputs & (1 << i))) continue;
    if (!machineSpent(i)) return false;
    any = true;
  }
  return any;
}

// Chạy mỗi 10 ms, độc lập với mạng
void controlTask(void*) {
  static Button estop;
  static Button buttons[MACHINE_COUNT];
  esp_task_wdt_add(NULL);

  for (;;) {
    esp_task_wdt_reset();
    uint32_t now = millis();
    updateButton(estop, PIN_ESTOP, now);
    int8_t clicked = -1;
    for (uint8_t i = 0; i < MACHINE_COUNT; i++) {
      if (updateButton(buttons[i], PIN_BUTTONS[i], now)) clicked = i;
    }

    uint8_t on = 0;
    portENTER_CRITICAL(&washMux);
    if (run.active) {
      uint32_t elapsed = millis() - run.startMs; // Đọc lại trong khóa: lượt có thể vừa bắt đầu
      uint32_t nowMs = millis();
      // Cộng giờ cho máy vừa đóng điện ở nhịp trước, hết phần riêng thì tắt máy đó
      if (run.machine >= 0 && nowMs - run.switchMs >= SWITCH_DELAY_MS) {
        run.usedMs[run.machine] += nowMs - run.tickMs;
        if (machineSpent(run.machine)) run.machine = -1;
      }
      run.tickMs = nowMs;
      if (estop.pressed || elapsed >= run.durationMs || allMachinesSpent()) {
        run.active = false;
        run.elapsedMs = elapsed;
        run.end = estop.pressed ? WashEnd::Estop : WashEnd::Timeout;
      } else {
        // Bấm máy khác thì đổi, bấm lại máy đang chạy thì tạm dừng; máy không có trong gói hoặc đã hết phần thì bỏ qua
        if (run.choose && clicked >= 0 && (run.outputs & (1 << clicked)) && !machineSpent(clicked)) {
          run.machine = run.machine == clicked ? -1 : clicked;
          run.switchMs = nowMs;
        }
        on = run.outputs & MASK_LIGHT;
        if (run.machine >= 0 && nowMs - run.switchMs >= SWITCH_DELAY_MS) on |= 1 << run.machine;
      }
    }
    portEXIT_CRITICAL(&washMux);

    // Ngắt trước, đóng sau
    for (uint8_t i = 0; i < 4; i++) if (!(on & (1 << i))) writeRelay(i, false);
    for (uint8_t i = 0; i < 4; i++) if (on & (1 << i)) writeRelay(i, true);
    vTaskDelay(pdMS_TO_TICKS(10));
  }
}

void beginWash(uint8_t outputs, bool choose, uint32_t durationSec, const uint32_t limitSec[MACHINE_COUNT]) {
  int8_t first = -1;
  if (!choose) {
    for (uint8_t i = 0; i < MACHINE_COUNT && first < 0; i++) if (outputs & (1 << i)) first = i;
  }
  uint32_t now = millis();
  portENTER_CRITICAL(&washMux);
  run.outputs = outputs;
  run.choose = choose;
  run.machine = first;
  run.startMs = now;
  run.switchMs = now;
  run.durationMs = durationSec * 1000UL;
  run.elapsedMs = 0;
  run.tickMs = now;
  for (uint8_t i = 0; i < MACHINE_COUNT; i++) {
    run.limitMs[i] = limitSec[i] * 1000UL;
    run.usedMs[i] = 0;
  }
  run.end = WashEnd::None;
  run.active = true;
  portEXIT_CRITICAL(&washMux);
}

// Máy chủ yêu cầu dừng: controlTask ngắt mọi relay ở nhịp kế tiếp (≤ 10 ms)
void stopWash() {
  portENTER_CRITICAL(&washMux);
  if (run.active) {
    run.active = false;
    run.elapsedMs = millis() - run.startMs;
    run.end = WashEnd::Remote;
  }
  portEXIT_CRITICAL(&washMux);
}

// Khách chọn máy trên điện thoại: output là bit của máy, 0 = tạm dừng. Máy không có trong gói thì bỏ qua.
void selectMachine(uint8_t output) {
  int8_t index = -1;
  for (uint8_t i = 0; i < MACHINE_COUNT; i++) if (output == (1 << i)) index = i;
  if (output != 0 && index < 0) return;
  portENTER_CRITICAL(&washMux);
  if (run.active && run.choose && run.machine != index && (index < 0 || ((run.outputs & (1 << index)) && !machineSpent(index)))) {
    run.machine = index;
    run.switchMs = millis();
  }
  portEXIT_CRITICAL(&washMux);
}

WashRun washSnapshot() {
  portENTER_CRITICAL(&washMux);
  WashRun copy = run;
  portEXIT_CRITICAL(&washMux);
  return copy;
}

void updateStatusLed() {
  uint32_t now = millis();
  if (setupMode) {
    // Chớp ngắn mỗi giây: đang chờ cài đặt bằng điện thoại
    setLed((now % 1000) < 100);
    return;
  }
  if (!networkConnected()) {
    // Nháy chậm 600ms: đang chờ Wi-Fi
    if (now - lastLedToggleMs >= 600) {
      lastLedToggleMs = now;
      ledState = !ledState;
      setLed(ledState);
    }
    return;
  }

  if (currentState == WashState::Washing) {
    // Nháy nhanh 150ms: máy đang chạy
    if (now - lastLedToggleMs >= 150) {
      lastLedToggleMs = now;
      ledState = !ledState;
      setLed(ledState);
    }
  } else {
    // Sáng liên tục: đã kết nối Wi-Fi và sẵn sàng
    setLed(true);
  }
}

bool isEmergencyButtonPressed() {
  if (digitalRead(PIN_ESTOP) == LOW) {
    delay(30); // Chống dội phím 30ms
    return digitalRead(PIN_ESTOP) == LOW;
  }
  return false;
}

// ======================== GIAO TIẾP HTTP/HTTPS ========================
bool beginRequest(HTTPClient& http, WiFiClient& plainClient, WiFiClientSecure& secureClient, const String& path) {
  String url = cfg.server + path;
  http.setTimeout(HTTP_TIMEOUT_MS);
  http.setReuse(false);

  bool ok = false;
  if (url.startsWith("https://")) {
    if (ROOT_CA_PEM != nullptr) {
      secureClient.setCACert(ROOT_CA_PEM);
    } else {
      secureClient.setInsecure(); // Chỉ dùng khi thử nghiệm; sản xuất nên cấu hình ROOT_CA_PEM
    }
    ok = http.begin(secureClient, url);
  } else {
    ok = http.begin(plainClient, url);
  }

  if (ok) {
    http.addHeader("X-Device-Id", cfg.deviceId);
    http.addHeader("X-Device-Key", cfg.deviceKey);
    http.addHeader("X-Firmware-Version", FIRMWARE_VERSION);
  }
  return ok;
}

// Gửi POST /api/v1/iot/ack và trả về true CHỈ KHI server trả HTTP 200 với allow=true và cmd="RUN"
bool sendAck(const String& sessionCode, bool okFlag, const char* reason) {
  if (!networkConnected()) return false;

  WiFiClient plainClient;
  WiFiClientSecure secureClient;
  HTTPClient http;
  if (!beginRequest(http, plainClient, secureClient, "/api/v1/iot/ack")) {
    Serial.println("[ACK] Không mở được kết nối HTTP.");
    return false;
  }

  http.addHeader("Content-Type", "application/json");

  JsonDocument reqDoc;
  reqDoc["session_code"] = sessionCode;
  reqDoc["ok"] = okFlag;
  if (reason != nullptr && strlen(reason) > 0) {
    reqDoc["reason"] = reason;
  } else {
    reqDoc["reason"] = nullptr;
  }

  String body;
  serializeJson(reqDoc, body);

  int httpCode = http.POST(body);
  String payload = (httpCode > 0) ? http.getString() : "";
  http.end();

  Serial.printf("[ACK] HTTP %d -> %s\n", httpCode, payload.c_str());
  if (httpCode != 200) return false;

  JsonDocument resDoc;
  if (deserializeJson(resDoc, payload) != DeserializationError::Ok) {
    Serial.println("[ACK] Lỗi phân tích JSON phản hồi.");
    return false;
  }

  bool allow = resDoc["allow"] | false;
  const char* cmd = resDoc["cmd"] | "STOP";
  return allow && strcmp(cmd, "RUN") == 0;
}

// Gửi POST /api/v1/iot/done
bool sendDone(const String& sessionCode, bool okFlag, uint32_t actualSec, const char* reason) {
  if (!networkConnected()) return false;

  WiFiClient plainClient;
  WiFiClientSecure secureClient;
  HTTPClient http;
  if (!beginRequest(http, plainClient, secureClient, "/api/v1/iot/done")) {
    return false;
  }

  http.addHeader("Content-Type", "application/json");

  JsonDocument reqDoc;
  reqDoc["session_code"] = sessionCode;
  reqDoc["ok"] = okFlag;
  reqDoc["actual_sec"] = actualSec;
  if (reason != nullptr && strlen(reason) > 0) {
    reqDoc["reason"] = reason;
  } else {
    reqDoc["reason"] = nullptr;
  }

  String body;
  serializeJson(reqDoc, body);

  int httpCode = http.POST(body);
  String payload = (httpCode > 0) ? http.getString() : "";
  http.end();

  Serial.printf("[DONE] HTTP %d -> %s\n", httpCode, payload.c_str());
  return httpCode == 200;
}

// Báo kết thúc lượt về máy chủ (relay đã được controlTask ngắt); tự gửi lại nếu mất mạng
void finishWash(bool okFlag, const char* reason, uint32_t elapsedSec) {
  String finishedCode = activeSession;

  currentState = WashState::Idle;
  activeSession = "";
  lastWashEndMs = millis();

  Serial.printf("[WASH] Đã ngắt mọi máy, lượt %s (đã chạy %lus, ok=%d, lý do=%s)\n",
                finishedCode.c_str(), (unsigned long)elapsedSec, okFlag ? 1 : 0, reason ? reason : "Hoàn tất");

  if (!finishedCode.isEmpty()) {
    if (!sendDone(finishedCode, okFlag, elapsedSec, reason)) {
      pendingDoneReport = true;
      pendingDoneSession = finishedCode;
      pendingDoneOk = okFlag;
      pendingDoneSec = elapsedSec;
      pendingDoneReason = reason ? String(reason) : "";
      Serial.println("[DONE] Tạm lưu báo cáo kết thúc để gửi lại khi có mạng.");
    }
  }
}

void handleStartCommand(const String& sessionCode, uint32_t durationSec, int expiresInSec, uint8_t outputs, bool choose,
                        const uint32_t limitSec[MACHINE_COUNT]) {
  // 1. Bảo vệ chống chạy lệnh cũ hoặc dữ liệu bất thường
  if (sessionCode.isEmpty() || durationSec == 0 || durationSec > MAX_DURATION_SEC || (outputs & 7) == 0) {
    Serial.println("[START] Lệnh không hợp lệ -> bỏ qua.");
    return;
  }
  if (expiresInSec <= 0) {
    Serial.printf("[START] Lệnh %s đã hết hạn (expires_in_sec=%d) -> không đóng relay.\n",
                  sessionCode.c_str(), expiresInSec);
    return;
  }
  if (currentState == WashState::Washing) {
    Serial.println("[START] Khoang đang chạy lượt khác -> từ chối.");
    sendAck(sessionCode, false, "Thiết bị đang bận lượt khác");
    return;
  }
  if (isEmergencyButtonPressed()) {
    Serial.println("[START] Nút dừng khẩn cấp đang bị nhấn -> từ chối.");
    sendAck(sessionCode, false, "Nút dừng khẩn cấp đang kích hoạt");
    return;
  }

  // 2. Xin máy chủ chốt thanh toán TRƯỚC; bị từ chối hoặc mất mạng thì không máy nào được đóng điện
  Serial.printf("[START] Nhận lượt %s, %lus, máy=%u, chọn bằng nút=%d (còn hạn %ds)...\n",
                sessionCode.c_str(), (unsigned long)durationSec, outputs, choose ? 1 : 0, expiresInSec);
  if (!sendAck(sessionCode, true, nullptr)) {
    Serial.printf("[START] Máy chủ không cho phép chạy -> không bật máy, lượt %s!\n", sessionCode.c_str());
    return;
  }

  // 3. Bắt đầu tính giờ
  beginWash(outputs, choose, durationSec, limitSec);
  lastSelectSeq = 0;
  currentState  = WashState::Washing;
  activeSession = sessionCode;
  Serial.printf("[WASH] Bắt đầu lượt %s (%lus).%s\n", activeSession.c_str(), (unsigned long)durationSec,
                choose ? " Chờ khách bấm nút chọn máy." : "");
}

void pollServer() {
  if (!networkConnected()) return;

  // Nếu còn báo cáo /done chưa gửi được ở lần trước thì ưu tiên gửi trước
  if (pendingDoneReport) {
    if (sendDone(pendingDoneSession, pendingDoneOk, pendingDoneSec,
                 pendingDoneReason.isEmpty() ? nullptr : pendingDoneReason.c_str())) {
      pendingDoneReport = false;
      pendingDoneSession = "";
      pendingDoneReason = "";
    }
    return;
  }

  WiFiClient plainClient;
  WiFiClientSecure secureClient;
  HTTPClient http;
  if (!beginRequest(http, plainClient, secureClient, "/api/v1/iot/poll")) {
    Serial.println("[POLL] Không khởi tạo được HTTP.");
    return;
  }

  if (currentState == WashState::Washing) {
    // Báo máy đang chạy thật để điện thoại khách hiện đúng, kể cả khi bấm nút tại khoang
    WashRun now = washSnapshot();
    http.addHeader("X-Wash-Session", activeSession);
    http.addHeader("X-Wash-Machine", String(now.active && now.machine >= 0 ? 1 << now.machine : 0));
    // Số giây từng máy đã chạy (xịt nước, bọt tuyết, hút bụi) để điện thoại hiện phút còn lại từng máy
    http.addHeader("X-Wash-Used", String(now.usedMs[0] / 1000) + "," + String(now.usedMs[1] / 1000) + "," + String(now.usedMs[2] / 1000));
  }
  String sentOtaError = otaErrorReport;
  if (!sentOtaError.isEmpty()) http.addHeader("X-Ota-Error", sentOtaError);

  int httpCode = http.GET();
  String payload = (httpCode > 0) ? http.getString() : "";
  http.end();

  if (httpCode == 401) {
    Serial.println("[POLL] 401 Unauthorized — Kiểm tra lại mã thiết bị, khóa thiết bị hoặc gói Rửa xe IoT.");
    return;
  }
  if (httpCode != 200) {
    Serial.printf("[POLL] Lỗi HTTP %d\n", httpCode);
    return;
  }

  JsonDocument doc;
  if (deserializeJson(doc, payload) != DeserializationError::Ok) {
    Serial.println("[POLL] Lỗi phân tích JSON.");
    return;
  }

  // Máy chủ đã nhận: bản chương trình này chạy được (hủy quay về bản cũ), lỗi cập nhật đã báo xong
  confirmFirmware();
  if (otaErrorReport == sentOtaError) otaErrorReport = "";
  readOtaOffer(doc);

  uint32_t serverPollMs = doc["poll_ms"] | DEFAULT_POLL_MS;
  pollIntervalMs = constrain(serverPollMs, 1000UL, 10000UL);

  const char* cmd = doc["cmd"] | "IDLE";
  if (strcmp(cmd, "STOP") == 0) {
    String code = doc["session_code"] | "";
    if (currentState == WashState::Washing && (code.isEmpty() || code == activeSession)) {
      Serial.println("[POLL] Nhận lệnh STOP khẩn cấp từ quản trị!");
      stopWash(); // loop() báo kết thúc về máy chủ
    }
  } else if (currentState == WashState::Washing && !doc["select"].isNull()) {
    String code = doc["session_code"] | "";
    int seq = doc["select_seq"] | 0;
    // Máy chủ gửi lặp cùng một lệnh trong vài giây: chỉ làm một lần, để không đè lên nút khách bấm sau đó
    if (code == activeSession && seq != lastSelectSeq) {
      lastSelectSeq = seq;
      selectMachine((uint8_t)(doc["select"] | 0));
    }
  } else if (strcmp(cmd, "START") == 0) {
    String code = doc["session_code"] | "";
    uint32_t durationSec = doc["duration_sec"] | 0;
    int expiresInSec = doc["expires_in_sec"] | 0;
    // Máy chủ bản cũ không gửi 2 trường này: chỉ chạy máy xịt nước như trước
    uint8_t outputs = (uint8_t)((doc["outputs"] | 1) & 15);
    bool choose = doc["choose"] | false;
    // Thời gian riêng từng máy (từ 1.4.0): {"1":900,"2":120,"4":480} theo bit máy; không có = chỉ tính tổng
    uint32_t limitSec[MACHINE_COUNT] = {0, 0, 0};
    JsonObject limits = doc["limits"].as<JsonObject>();
    if (!limits.isNull()) {
      for (uint8_t i = 0; i < MACHINE_COUNT; i++) {
        uint32_t s = limits[String(1 << i)] | 0;
        limitSec[i] = min(s, (uint32_t)MAX_DURATION_SEC);
      }
    }
    handleStartCommand(code, durationSec, expiresInSec, outputs, choose, limitSec);
  }
}

// ======================== CẬP NHẬT TỪ XA (OTA) ========================
// Máy chủ mời trong câu trả lời IDLE: {"ota":{"version","url","size","sha256","sig"}}. Tủ chỉ tải khi đã nghỉ
// OTA_IDLE_MS, ghi vào vùng chương trình CÒN LẠI (bản đang chạy không bị đụng), rồi kiểm 3 lớp trước khi chuyển:
// đủ kích thước · SHA-256 đúng · chữ ký ECDSA đúng FIRMWARE_PUBLIC_KEY_PEM. Sai bất kỳ lớp nào thì bỏ, tủ chạy tiếp bản cũ.

// Lõi Arduino ESP32 gọi hàm này lúc khởi động: true = để chương trình tự xác nhận bản mới chạy được (confirmFirmware),
// không tự xác nhận ngay. Bootloader có bật quay về (rollback) thì bản mới treo / khởi động lại trước khi xác nhận sẽ tự quay về.
extern "C" bool verifyRollbackLater() { return true; }

bool firmwarePendingVerify() {
  const esp_partition_t* running = esp_ota_get_running_partition();
  esp_ota_img_states_t state;
  return running != nullptr && esp_ota_get_state_partition(running, &state) == ESP_OK && state == ESP_OTA_IMG_PENDING_VERIFY;
}

// Gọi khi hỏi máy chủ thành công
void confirmFirmware() {
  if (firmwareConfirmed) return;
  firmwareConfirmed = true;
  if (firmwarePendingVerify()) {
    esp_ota_mark_app_valid_cancel_rollback();
    Serial.printf("[CẬP NHẬT] Bản %s chạy tốt, đã xác nhận.\n", FIRMWARE_VERSION);
  }
}

// Bản mới mà 5 phút chưa hỏi được máy chủ (lỗi mạng trong bản mới) thì quay về bản cũ
void checkFirmwareTrial() {
  if (firmwareConfirmed || currentState != WashState::Idle || millis() < OTA_VERIFY_MS) return;
  if (firmwarePendingVerify()) {
    Serial.println("[CẬP NHẬT] Bản mới không kết nối được máy chủ, quay về bản cũ.");
    esp_ota_mark_app_invalid_rollback_and_reboot();
  }
  firmwareConfirmed = true; // Không phải bản đang thử: thôi kiểm
}

void otaFail(const String& version, const char* code) {
  otaFailedVersion = version;
  otaFailedMs = millis();
  otaErrorReport = version + ":" + code;
  Serial.printf("[CẬP NHẬT] Bản %s không cập nhật được (%s). Vẫn chạy bản %s.\n", version.c_str(), code, FIRMWARE_VERSION);
}

void readOtaOffer(JsonDocument& doc) {
  otaOffer.ready = false;
  JsonObject o = doc["ota"].as<JsonObject>();
  if (o.isNull()) return;
  String version = o["version"] | "";
  String url = o["url"] | "";
  uint32_t size = o["size"] | 0;
  if (version.isEmpty() || version == FIRMWARE_VERSION || !url.startsWith("/") || size == 0) return;
  if (version == otaFailedVersion && millis() - otaFailedMs < OTA_RETRY_MS) return;
  if (FIRMWARE_PUBLIC_KEY_PEM == nullptr) {
    otaFail(version, "nokey");
    return;
  }
  otaOffer.version = version;
  otaOffer.url = url;
  otaOffer.size = size;
  otaOffer.sha256 = o["sha256"] | "";
  otaOffer.sig = o["sig"] | "";
  otaOffer.ready = true;
}

bool sha256Matches(const uint8_t hash[32], const String& hex) {
  if (hex.length() != 64) return false;
  char buf[65];
  for (int i = 0; i < 32; i++) snprintf(buf + i * 2, 3, "%02x", hash[i]);
  return hex.equalsIgnoreCase(buf);
}

bool signatureValid(const uint8_t hash[32], const String& sigBase64) {
  uint8_t sig[160];
  size_t sigLen = 0;
  if (mbedtls_base64_decode(sig, sizeof(sig), &sigLen, (const uint8_t*)sigBase64.c_str(), sigBase64.length()) != 0) return false;
  mbedtls_pk_context pk;
  mbedtls_pk_init(&pk);
  int rc = mbedtls_pk_parse_public_key(&pk, (const uint8_t*)FIRMWARE_PUBLIC_KEY_PEM, strlen(FIRMWARE_PUBLIC_KEY_PEM) + 1);
#if MBEDTLS_VERSION_MAJOR >= 4 // Lõi esp32 4.x
  bool isEc = rc == 0 && mbedtls_pk_can_do_psa(&pk, PSA_ALG_ECDSA(PSA_ALG_SHA_256), PSA_KEY_USAGE_VERIFY_HASH);
#else                          // Lõi esp32 3.x
  bool isEc = rc == 0 && mbedtls_pk_can_do(&pk, MBEDTLS_PK_ECKEY);
#endif
  if (rc == 0) rc = isEc ? mbedtls_pk_verify(&pk, MBEDTLS_MD_SHA256, hash, 32, sig, sigLen) : -1;
  mbedtls_pk_free(&pk);
  return rc == 0;
}

bool otaReadyToRun() {
  return otaOffer.ready && currentState == WashState::Idle && !pendingDoneReport && !setupMode
      && millis() >= OTA_IDLE_MS && millis() - lastWashEndMs >= OTA_IDLE_MS && !isEmergencyButtonPressed();
}

void performOta() {
  OtaOffer o = otaOffer;
  otaOffer.ready = false;
  Serial.printf("[CẬP NHẬT] Tải bản %s (%lu byte)...\n", o.version.c_str(), (unsigned long)o.size);

  WiFiClient plainClient;
  WiFiClientSecure secureClient;
  HTTPClient http;
  if (!beginRequest(http, plainClient, secureClient, o.url)) { otaFail(o.version, "connect"); return; }
  http.setTimeout(OTA_READ_TIMEOUT_MS);
  int code = http.GET();
  if (code != 200) {
    http.end();
    otaFail(o.version, code == 404 ? "notfound" : "http");
    return;
  }
  if (http.getSize() != (int)o.size) { http.end(); otaFail(o.version, "size"); return; }
  if (!Update.begin(o.size, U_FLASH)) { http.end(); otaFail(o.version, "space"); return; }

  psa_hash_operation_t sha = PSA_HASH_OPERATION_INIT;
  bool hashOk = psa_crypto_init() == PSA_SUCCESS && psa_hash_setup(&sha, PSA_ALG_SHA_256) == PSA_SUCCESS;
  WiFiClient* stream = http.getStreamPtr();
  static uint8_t buf[2048];
  uint32_t got = 0;
  uint32_t lastData = millis();
  bool writeOk = true;
  while (got < o.size) {
    esp_task_wdt_reset();
    size_t avail = stream->available();
    if (avail == 0) {
      if (!http.connected() || millis() - lastData > OTA_READ_TIMEOUT_MS) break;
      delay(5);
      continue;
    }
    size_t want = min(min(avail, sizeof(buf)), (size_t)(o.size - got));
    int n = stream->readBytes(buf, want);
    if (n <= 0) break;
    lastData = millis();
    hashOk = hashOk && psa_hash_update(&sha, buf, n) == PSA_SUCCESS;
    if (Update.write(buf, n) != (size_t)n) { writeOk = false; break; }
    got += n;
  }
  http.end();
  uint8_t hash[32] = {0};
  size_t hashLen = 0;
  hashOk = hashOk && psa_hash_finish(&sha, hash, sizeof(hash), &hashLen) == PSA_SUCCESS && hashLen == sizeof(hash);
  psa_hash_abort(&sha);

  const char* err = nullptr;
  if (!writeOk) err = "write";
  else if (got != o.size) err = "timeout";
  else if (!hashOk || !sha256Matches(hash, o.sha256)) err = "sha";
  else if (!signatureValid(hash, o.sig)) err = "sig";
  if (err != nullptr) {
    Update.abort();
    otaFail(o.version, err);
    return;
  }
  if (!Update.end(true)) { otaFail(o.version, "image"); return; }

  Serial.printf("[CẬP NHẬT] Đã ghi bản %s, khởi động lại.\n", o.version.c_str());
  delay(300);
  ESP.restart();
}

void ensureWifiConnected() {
  if (networkConnected() || cfg.ssid.isEmpty()) return;

  uint32_t now = millis();
  if (now - lastWifiCheckMs < WIFI_RETRY_MS) return;
  lastWifiCheckMs = now;

  Serial.printf("[WIFI] Đang kết nối tới %s...\n", cfg.ssid.c_str());
  WiFi.disconnect(false);
  WiFi.begin(cfg.ssid.c_str(), cfg.password.c_str());
}

// ======================== CẤU HÌNH LƯU TRÊN BO ========================
bool configComplete() {
  return (BO_ETH01 || !cfg.ssid.isEmpty()) && !cfg.server.isEmpty() && !cfg.deviceId.isEmpty() && !cfg.deviceKey.isEmpty();
}

void loadConfig() {
  cfg = { WIFI_SSID, WIFI_PASSWORD, SERVER_BASE_URL, DEVICE_ID, DEVICE_KEY };
  configJustSaved = false;

  Preferences prefs;
  if (!prefs.begin("carwash", true)) return; // Chưa lưu lần nào
  if (prefs.getBool("saved", false)) {
    cfg.ssid      = prefs.getString("ssid", "");
    cfg.password  = prefs.getString("pass", "");
    cfg.server    = prefs.getString("server", "");
    cfg.deviceId  = prefs.getString("devid", "");
    cfg.deviceKey = prefs.getString("devkey", "");
    configJustSaved = prefs.getBool("new", false);
  }
  prefs.end();
}

bool saveConfig(const DeviceConfig& c) {
  Preferences prefs;
  if (!prefs.begin("carwash", false)) return false;
  prefs.putString("ssid", c.ssid);
  prefs.putString("pass", c.password);
  prefs.putString("server", c.server);
  prefs.putString("devid", c.deviceId);
  prefs.putString("devkey", c.deviceKey);
  prefs.putBool("new", true);
  bool ok = prefs.putBool("saved", true) == 1
            && prefs.getString("ssid", "") == c.ssid
            && prefs.getString("pass", "") == c.password
            && prefs.getString("server", "") == c.server
            && prefs.getString("devid", "") == c.deviceId
            && prefs.getString("devkey", "") == c.deviceKey;
  prefs.end();
  return ok;
}

void clearNewFlag() {
  configJustSaved = false;
  Preferences prefs;
  if (prefs.begin("carwash", false)) {
    prefs.putBool("new", false);
    prefs.end();
  }
}

// ======================== CÀI ĐẶT BẰNG ĐIỆN THOẠI ========================
String htmlEscape(const String& in) {
  String out;
  out.reserve(in.length() + 16);
  for (size_t i = 0; i < in.length(); i++) {
    char c = in[i];
    if (c == '&') out += "&amp;";
    else if (c == '<') out += "&lt;";
    else if (c == '>') out += "&gt;";
    else if (c == '"') out += "&quot;";
    else if (c == '\'') out += "&#39;";
    else out += c;
  }
  return out;
}

String setupPage(const DeviceConfig& v) {
  String h = F("<!DOCTYPE html><html lang='vi'><head><meta charset='utf-8'>"
               "<meta name='viewport' content='width=device-width,initial-scale=1'><title>Cài đặt khoang rửa xe</title>"
               "<style>body{font:16px system-ui,sans-serif;max-width:440px;margin:0 auto;padding:16px}"
               "label{display:block;margin:16px 0 4px;font-weight:600}small{display:block;margin-top:4px}"
               "input,button{font-size:16px;width:100%;min-height:48px;padding:10px;box-sizing:border-box}"
               "button{margin-top:24px;font-weight:700}.loi{border:2px solid;padding:12px}</style></head><body>"
               "<h1>Cài đặt khoang rửa xe</h1>");
  if (!setupMessage.isEmpty()) h += "<p class='loi'>" + htmlEscape(setupMessage) + "</p>";
  h += F("<form method='post' action='/luu'><label for='s'>Tên Wi-Fi của trạm (cắm dây LAN thì bỏ trống)</label>"
         "<input id='s' name='ssid' list='ds' maxlength='32' autocapitalize='none' autocorrect='off' value='");
  h += htmlEscape(v.ssid);
  h += "'><datalist id='ds'>" + wifiOptions + "</datalist>";
  h += F("<small>Chọn trong danh sách hoặc gõ tay. Chỉ dùng được Wi-Fi 2.4 GHz.</small>"
         "<label for='p'>Mật khẩu Wi-Fi</label>"
         "<input id='p' name='pass' maxlength='63' autocomplete='off' autocapitalize='none' autocorrect='off'>"
         "<small>Để trống nếu Wi-Fi không có mật khẩu.</small>"
         "<label for='u'>Địa chỉ máy chủ</label>"
         "<input id='u' name='server' type='url' maxlength='150' required placeholder='https://' value='");
  h += htmlEscape(v.server);
  h += F("'><label for='d'>Mã thiết bị</label>"
         "<input id='d' name='devid' maxlength='64' required autocapitalize='characters' autocorrect='off' value='");
  h += htmlEscape(v.deviceId);
  h += F("'><label for='k'>Khóa thiết bị</label>"
         "<input id='k' name='devkey' maxlength='128' autocomplete='off' autocapitalize='none' autocorrect='off'>");
  if (!cfg.deviceKey.isEmpty()) h += F("<small>Để trống nếu giữ khóa đang dùng.</small>");
  h += F("<button>Lưu và kết nối</button></form></body></html>");
  return h;
}

void sendSetupPage(int code, const DeviceConfig& v) {
  setupServer.sendHeader("Cache-Control", "no-store");
  setupServer.send(code, "text/html; charset=utf-8", setupPage(v));
}

void handleSetupSave() {
  setupActivityMs = millis();
  DeviceConfig n;
  n.ssid      = setupServer.arg("ssid");
  n.password  = setupServer.arg("pass");
  n.server    = setupServer.arg("server");
  n.deviceId  = setupServer.arg("devid");
  n.deviceKey = setupServer.arg("devkey");
  n.server.trim();
  n.deviceId.trim();
  n.deviceKey.trim();
  while (n.server.endsWith("/")) n.server.remove(n.server.length() - 1);

  setupMessage = "";
  if ((!BO_ETH01 && n.ssid.isEmpty()) || n.ssid.length() > 32) {
    setupMessage = "Chưa có tên Wi-Fi, hoặc tên quá dài.";
  } else if (!n.password.isEmpty() && (n.password.length() < 8 || n.password.length() > 63)) {
    setupMessage = "Mật khẩu Wi-Fi phải từ 8 đến 63 ký tự.";
  } else if (!n.server.startsWith("https://") && !n.server.startsWith("http://")) {
    setupMessage = "Địa chỉ máy chủ phải bắt đầu bằng https://";
  } else if (n.deviceId.isEmpty()) {
    setupMessage = "Chưa nhập mã thiết bị.";
  } else if (n.deviceKey.isEmpty()) {
    // Không gửi khóa cũ sang máy chủ khác hay dùng cho khoang khác
    if (cfg.deviceKey.isEmpty() || n.server != cfg.server || n.deviceId != cfg.deviceId) {
      setupMessage = "Hãy nhập khóa thiết bị (bắt buộc khi cài lần đầu, đổi máy chủ hoặc đổi mã thiết bị).";
    } else {
      n.deviceKey = cfg.deviceKey;
    }
  }
  if (!setupMessage.isEmpty()) {
    sendSetupPage(400, n);
    return;
  }
  if (!saveConfig(n)) {
    setupMessage = "Chưa lưu được vào bộ nhớ của bo. Hãy bấm lưu lại.";
    sendSetupPage(500, n);
    return;
  }

  setupServer.send(200, "text/html; charset=utf-8",
    F("<!DOCTYPE html><html lang='vi'><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>"
      "<body style='font:18px system-ui,sans-serif;padding:16px'><h1>Đã lưu</h1>"
      "<p>Thiết bị đang khởi động lại. Khoang hiện trực tuyến trên trang quản lý là đã có mạng.</p>"
      "<p>Nếu sau khoảng 1 phút Wi-Fi cài đặt hiện lại thì thiết bị chưa có mạng: kiểm tra dây LAN, hoặc nhập lại tên và mật khẩu Wi-Fi.</p></body></html>"));
  restartAtMs = millis() + 2000; // Chờ điện thoại nhận xong trang rồi mới khởi động lại
  if (restartAtMs == 0) restartAtMs = 1;
}

void startSetupMode(const String& message) {
  if (setupMode || currentState == WashState::Washing) return;
  setupMode = true;
  setupMessage = message;
  Serial.println("[SETUP] Mở chế độ cài đặt bằng điện thoại.");

  WiFi.setAutoReconnect(false);
  WiFi.disconnect(false);
  delay(100);
  esp_task_wdt_reset();
  wifiOptions = "";
  int found = WiFi.scanNetworks(false, false, false, 150);
  for (int i = 0; i < found && i < 20; i++) {
    if (!WiFi.SSID(i).isEmpty()) wifiOptions += "<option value='" + htmlEscape(WiFi.SSID(i)) + "'>";
  }
  WiFi.scanDelete();
  esp_task_wdt_reset();

  WiFi.mode(WIFI_AP);
  String apName = "RuaXe-" + (cfg.deviceId.isEmpty() ? String((uint32_t)(ESP.getEfuseMac() >> 24), HEX) : cfg.deviceId);
  if (apName.length() > 32) apName = apName.substring(0, 32);
  if (!WiFi.softAP(apName.c_str(), SETUP_AP_PASSWORD)) {
    Serial.println("[SETUP] Không phát được Wi-Fi cài đặt (SETUP_AP_PASSWORD phải từ 8 đến 63 ký tự).");
  }
  setupDns.start(53, "*", WiFi.softAPIP());

  setupServer.on("/", HTTP_GET, []() {
    setupActivityMs = millis();
    sendSetupPage(200, cfg);
  });
  setupServer.on("/luu", HTTP_POST, handleSetupSave);
  // Điện thoại tự dò mạng: chuyển mọi địa chỉ về trang cài đặt để trang tự bật lên
  setupServer.onNotFound([]() {
    setupServer.sendHeader("Location", "http://" + WiFi.softAPIP().toString() + "/");
    setupServer.send(302, "text/plain", "");
  });
  setupServer.begin();
  setupActivityMs = millis();
  Serial.printf("[SETUP] Wi-Fi: %s | Mở http://%s\n", apName.c_str(), WiFi.softAPIP().toString().c_str());
}

void runSetupMode() {
  setupDns.processNextRequest();
  setupServer.handleClient();
  uint32_t now = millis();
  bool saved = restartAtMs != 0 && (int32_t)(now - restartAtMs) >= 0;
  bool timedOut = configComplete() && restartAtMs == 0 && now - setupActivityMs >= SETUP_TIMEOUT_MS;
  if (saved || timedOut) {
    Serial.println("[SETUP] Khởi động lại.");
    ESP.restart();
  }
}

// Chỉ nhận nút cài đặt khi máy KHÔNG rửa, để không ai làm gián đoạn lượt của khách
void checkSetupButton() {
  if (currentState == WashState::Washing || digitalRead(PIN_SETUP) != LOW) {
    setupHoldMs = 0;
    return;
  }
  uint32_t now = millis();
  if (setupHoldMs == 0) setupHoldMs = now ? now : 1;
  else if (now - setupHoldMs >= SETUP_HOLD_MS) startSetupMode("");
}

// ======================== SETUP & LOOP ========================
void setup() {
  // ĐẶT RELAY TẮT ĐẦU TIÊN (ghi mức tắt trước pinMode để tránh xung kích ngắn khi vừa cấp nguồn)
  for (uint8_t i = 0; i < 4; i++) {
    writeRelay(i, false);
    pinMode(PIN_RELAYS[i], OUTPUT);
    writeRelay(i, false);
  }

  if (PIN_LED >= 0) pinMode(PIN_LED, OUTPUT);
  setLed(false);

  for (uint8_t pin : PIN_BUTTONS) pinMode(pin, INPUT_PULLUP);

  pinMode(PIN_ESTOP, INPUT_PULLUP);
  pinMode(PIN_SETUP, INPUT_PULLUP);

  Serial.begin(115200);
  delay(200);
  Serial.println();
  Serial.println("=== Khoi dong bo dieu khien rua xe IoT ===");
  loadConfig();
  Serial.printf("Device ID: %s | Firmware: %s\n", cfg.deviceId.c_str(), FIRMWARE_VERSION);

  // Kích hoạt Watchdog phần cứng (tương thích cả ESP32 Arduino Core 2.x và 3.x)
#if ESP_IDF_VERSION >= ESP_IDF_VERSION_VAL(5, 0, 0)
  esp_task_wdt_config_t wdtConfig = {
    .timeout_ms = WDT_TIMEOUT_SEC * 1000,
    .idle_core_mask = 0,
    .trigger_panic = true,
  };
  esp_task_wdt_reconfigure(&wdtConfig);
#else
  esp_task_wdt_init(WDT_TIMEOUT_SEC, true);
#endif
  esp_task_wdt_add(NULL);
  if (xTaskCreatePinnedToCore(controlTask, "dieu-khien", 4096, nullptr, 3, nullptr, 1) != pdPASS) {
    Serial.println("[LỖI] Không tạo được tác vụ điều khiển, khởi động lại.");
    delay(1000);
    ESP.restart();
  }

  WiFi.persistent(false); // Wi-Fi chỉ lưu ở một nơi: mục "carwash"
  WiFi.mode(WIFI_STA);
  if (!configComplete()) {
    startSetupMode("");
    return;
  }
  WiFi.setAutoReconnect(true);
#if BO_ETH01
  // Địa chỉ PHY 1, MDC 23, MDIO 18, chân cấp xung 16, nhận xung nhịp ở GPIO0
  if (!ETH.begin(ETH_PHY_LAN8720, 1, 23, 18, 16, ETH_CLOCK_GPIO0_IN)) {
    Serial.println("[LAN] Không khởi động được cổng LAN, sẽ dùng Wi-Fi nếu có.");
  }
  lastWifiCheckMs = millis() - WIFI_RETRY_MS + LAN_WAIT_MS; // Chờ LAN trước, không có mới thử Wi-Fi
#else
  lastWifiCheckMs = millis() - WIFI_RETRY_MS; // Thử Wi-Fi ngay
#endif
}

void loop() {
  esp_task_wdt_reset();
  updateStatusLed();
  if (setupMode) {
    runSetupMode();
    delay(5);
    return;
  }
  checkSetupButton();
  if (setupMode) return;

  if (configJustSaved) {
    if (networkConnected()) {
      clearNewFlag();
    } else if (millis() >= FIRST_CONNECT_MS) {
      startSetupMode("Chưa có mạng. Hãy kiểm tra dây LAN, hoặc tên và mật khẩu Wi-Fi rồi lưu lại.");
      return;
    }
  }
  ensureWifiConnected();

  static bool wasOnline = false;
  bool online = networkConnected();
  if (online != wasOnline) {
    wasOnline = online;
    if (!online) Serial.println("[MẠNG] Mất kết nối.");
#if BO_ETH01
    else if (lanConnected()) Serial.printf("[MẠNG] Đã có mạng qua dây LAN, IP %s\n", ETH.localIP().toString().c_str());
#endif
    else Serial.printf("[MẠNG] Đã có mạng qua Wi-Fi, IP %s\n", WiFi.localIP().toString().c_str());
  }

  // 1. Theo dõi lượt đang chạy (controlTask tự ngắt máy; ở đây chỉ ghi nhật ký và báo máy chủ)
  if (currentState == WashState::Washing) {
    WashRun now = washSnapshot();
    static int8_t shownMachine = -1;
    if (now.active) {
      if (now.machine != shownMachine) {
        shownMachine = now.machine;
        Serial.printf("[MÁY] %s\n", shownMachine >= 0 ? MACHINE_NAMES[shownMachine] : "tạm dừng");
      }
    } else {
      shownMachine = -1;
      uint32_t sec = now.elapsedMs / 1000UL;
      if (now.end == WashEnd::Estop) finishWash(false, "Bấm nút dừng khẩn cấp tại khoang", sec);
      else if (now.end == WashEnd::Remote) finishWash(true, "Đã ngắt theo lệnh dừng khẩn cấp", sec);
      else finishWash(true, nullptr, sec);
    }
  }

  // 2. Hỏi lệnh máy chủ định kỳ (kể cả khi đang rửa để kịp nhận lệnh STOP khẩn cấp)
  uint32_t now = millis();
  if (now - lastPollMs >= pollIntervalMs) {
    lastPollMs = now;
    pollServer();
  }

  // 3. Cập nhật chương trình từ xa: chỉ khi tủ nghỉ đủ lâu; bản mới không kết nối được thì quay về bản cũ
  checkFirmwareTrial();
  if (otaReadyToRun()) performOta();

  delay(20);
}
