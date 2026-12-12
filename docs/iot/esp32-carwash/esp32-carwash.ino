/*
 * Bộ điều khiển rửa xe tự động IoT cho ESP32 (HTTP Polling)
 * Khớp 100% API của hệ thống:
 *   - GET  /api/v1/iot/poll  (heartbeat + nhận lệnh START / STOP / IDLE)
 *   - POST /api/v1/iot/ack   (xác nhận đã đóng relay → chờ server duyệt allow=true)
 *   - POST /api/v1/iot/done  (báo kết thúc chu trình hoặc đã dừng khẩn cấp)
 *
 * Thư viện cần cài trong Arduino IDE (Library Manager):
 *   - ArduinoJson (v7.x của Benoit Blanchon)
 * Board: ESP32 Dev Module (esp32 by Espressif Systems >= 3.x)
 */

#include <Arduino.h>
#include <WiFi.h>
#include <WiFiClient.h>
#include <WiFiClientSecure.h>
#include <HTTPClient.h>
#include <ArduinoJson.h>
#include <esp_idf_version.h>
#include <esp_task_wdt.h>

// ======================== CẤU HÌNH CẦN SỬA ========================
const char* WIFI_SSID       = "TEN_WIFI_TRAM";
const char* WIFI_PASSWORD   = "MAT_KHAU_WIFI";

// Địa chỉ máy chủ (KHÔNG có dấu '/' ở cuối).
// Máy thử nghiệm LAN: "http://192.168.1.10:5062"
// Máy chủ thật HTTPS: "https://ten-mien-cua-ban.vn"
const char* SERVER_BASE_URL = "http://192.168.1.10:5062";

// Lấy từ trang Quản lý -> Rửa xe IoT -> Khoang & Thiết bị (hiện 1 lần khi tạo / đổi khóa)
const char* DEVICE_ID       = "CW-01";
const char* DEVICE_KEY      = "DAN_KHOA_BI_MAT_48_KY_TU_VAO_DAY";

const char* FIRMWARE_VERSION = "1.0.0";

// Chứng chỉ Root CA cho HTTPS sản xuất (để nullptr chỉ dùng khi thử nghiệm nội bộ).
// Nên dán chứng chỉ Root CA (VD: ISRG Root X1 của Let's Encrypt) khi triển khai thực tế.
const char* ROOT_CA_PEM     = nullptr;

// ======================== CHÂN PHẦN CỨNG ========================
constexpr uint8_t PIN_RELAY        = 26;   // Chân điều khiển cuộn relay / contactor máy rửa
constexpr bool    RELAY_ACTIVE_LOW = true; // Đa số mạch relay quang 5V kích mức LOW (đổi false nếu kích mức HIGH)
constexpr uint8_t PIN_LED          = 2;    // LED trạng thái trên bo ESP32
constexpr uint8_t PIN_ESTOP        = 27;   // Nút dừng khẩn cấp vật lý (nối chân 27 với GND; không gắn nút vẫn chạy bình thường)

// ======================== THAM SỐ AN TOÀN ========================
constexpr uint32_t DEFAULT_POLL_MS   = 2000;  // Chu kỳ hỏi lệnh mặc định (server có thể điều chỉnh qua poll_ms)
constexpr uint32_t HTTP_TIMEOUT_MS   = 4000;  // Timeout HTTP ngắn để kịp cửa sổ ACK
constexpr uint32_t MAX_DURATION_SEC  = 3600;  // Giới hạn an toàn tối đa 60 phút
constexpr uint32_t WIFI_RETRY_MS     = 5000;
constexpr uint32_t WDT_TIMEOUT_SEC   = 15;    // Watchdog tự khởi động lại nếu treo mạch

// ======================== TRẠNG THÁI CHẠY ========================
enum class WashState {
  Idle,
  Washing,
};

WashState currentState   = WashState::Idle;
String    activeSession  = "";
uint32_t  washStartMs    = 0;
uint32_t  washDurationMs = 0;

// Hàng đợi báo /done khi Wi-Fi tạm rớt đúng lúc máy rửa xong
bool      pendingDoneReport = false;
String    pendingDoneSession = "";
bool      pendingDoneOk     = true;
uint32_t  pendingDoneSec    = 0;
String    pendingDoneReason = "";

uint32_t  pollIntervalMs  = DEFAULT_POLL_MS;
uint32_t  lastPollMs      = 0;
uint32_t  lastWifiCheckMs = 0;
uint32_t  lastLedToggleMs = 0;
bool      ledState        = false;

// ======================== HÀM ĐIỀU KHIỂN PHẦN CỨNG ========================
void setRelay(bool on) {
  if (RELAY_ACTIVE_LOW) {
    digitalWrite(PIN_RELAY, on ? LOW : HIGH);
  } else {
    digitalWrite(PIN_RELAY, on ? HIGH : LOW);
  }
}

void updateStatusLed() {
  uint32_t now = millis();
  if (WiFi.status() != WL_CONNECTED) {
    // Nháy chậm 600ms: đang chờ Wi-Fi
    if (now - lastLedToggleMs >= 600) {
      lastLedToggleMs = now;
      ledState = !ledState;
      digitalWrite(PIN_LED, ledState ? HIGH : LOW);
    }
    return;
  }

  if (currentState == WashState::Washing) {
    // Nháy nhanh 150ms: máy đang chạy
    if (now - lastLedToggleMs >= 150) {
      lastLedToggleMs = now;
      ledState = !ledState;
      digitalWrite(PIN_LED, ledState ? HIGH : LOW);
    }
  } else {
    // Sáng liên tục: đã kết nối Wi-Fi và sẵn sàng
    digitalWrite(PIN_LED, HIGH);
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
  String url = String(SERVER_BASE_URL) + path;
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
    http.addHeader("X-Device-Id", DEVICE_ID);
    http.addHeader("X-Device-Key", DEVICE_KEY);
    http.addHeader("X-Firmware-Version", FIRMWARE_VERSION);
  }
  return ok;
}

// Gửi POST /api/v1/iot/ack và trả về true CHỈ KHI server trả HTTP 200 với allow=true và cmd="RUN"
bool sendAck(const String& sessionCode, bool okFlag, const char* reason) {
  if (WiFi.status() != WL_CONNECTED) return false;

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
  if (WiFi.status() != WL_CONNECTED) return false;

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

// Kết thúc chu trình rửa an toàn: NGẮT RELAY TRƯỚC, sau đó báo server (tự gửi lại nếu mất Wi-Fi)
void finishWash(bool okFlag, const char* reason) {
  setRelay(false);
  uint32_t elapsedSec = (millis() - washStartMs) / 1000UL;
  String finishedCode = activeSession;

  currentState = WashState::Idle;
  activeSession = "";
  washDurationMs = 0;

  Serial.printf("[WASH] Ngắt relay lượt %s (đã chạy %lus, ok=%d, lý do=%s)\n",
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

void handleStartCommand(const String& sessionCode, uint32_t durationSec, int expiresInSec) {
  // 1. Bảo vệ chống chạy lệnh cũ hoặc dữ liệu bất thường
  if (sessionCode.isEmpty() || durationSec == 0 || durationSec > MAX_DURATION_SEC) {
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

  // 2. Đóng relay và gửi ACK ngay lập tức để server chốt trừ điểm (CommitAsync)
  Serial.printf("[START] Đóng relay lượt %s trong %lus (còn hạn %ds)...\n",
                sessionCode.c_str(), (unsigned long)durationSec, expiresInSec);
  setRelay(true);

  // 3. Nếu server từ chối (quá hạn Hold 8 giây) hoặc mất kết nối -> NGẮT RELAY NGAY
  bool allowed = sendAck(sessionCode, true, nullptr);
  if (!allowed) {
    setRelay(false);
    Serial.printf("[START] Server không cho phép chạy (allow=false/timeout) -> ĐÃ NGẮT RELAY lượt %s!\n",
                  sessionCode.c_str());
    return;
  }

  // 4. Server đã chốt điểm thành công -> bắt đầu đếm giờ chạy máy
  currentState   = WashState::Washing;
  activeSession  = sessionCode;
  washStartMs    = millis();
  washDurationMs = durationSec * 1000UL;
  Serial.printf("[WASH] Đang rửa lượt %s (%lus).\n", activeSession.c_str(), (unsigned long)durationSec);
}

void pollServer() {
  if (WiFi.status() != WL_CONNECTED) return;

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

  int httpCode = http.GET();
  String payload = (httpCode > 0) ? http.getString() : "";
  http.end();

  if (httpCode == 401) {
    Serial.println("[POLL] 401 Unauthorized — Kiểm tra lại DEVICE_ID, DEVICE_KEY hoặc gói Rửa xe IoT.");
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

  uint32_t serverPollMs = doc["poll_ms"] | DEFAULT_POLL_MS;
  pollIntervalMs = constrain(serverPollMs, 1000UL, 10000UL);

  const char* cmd = doc["cmd"] | "IDLE";
  if (strcmp(cmd, "STOP") == 0) {
    String code = doc["session_code"] | "";
    if (currentState == WashState::Washing && (code.isEmpty() || code == activeSession)) {
      Serial.println("[POLL] Nhận lệnh STOP khẩn cấp từ quản trị!");
      finishWash(true, "Đã ngắt theo lệnh dừng khẩn cấp");
    } else {
      setRelay(false);
    }
  } else if (strcmp(cmd, "START") == 0) {
    String code = doc["session_code"] | "";
    uint32_t durationSec = doc["duration_sec"] | 0;
    int expiresInSec = doc["expires_in_sec"] | 0;
    handleStartCommand(code, durationSec, expiresInSec);
  }
}

void ensureWifiConnected() {
  if (WiFi.status() == WL_CONNECTED) return;

  uint32_t now = millis();
  if (now - lastWifiCheckMs < WIFI_RETRY_MS) return;
  lastWifiCheckMs = now;

  Serial.printf("[WIFI] Đang kết nối tới %s...\n", WIFI_SSID);
  WiFi.disconnect(false);
  WiFi.begin(WIFI_SSID, WIFI_PASSWORD);
}

// ======================== SETUP & LOOP ========================
void setup() {
  // ĐẶT RELAY TẮT ĐẦU TIÊN (ghi mức tắt trước pinMode để tránh xung kích ngắn khi vừa cấp nguồn)
  setRelay(false);
  pinMode(PIN_RELAY, OUTPUT);
  setRelay(false);

  pinMode(PIN_LED, OUTPUT);
  digitalWrite(PIN_LED, LOW);

  pinMode(PIN_ESTOP, INPUT_PULLUP);

  Serial.begin(115200);
  delay(200);
  Serial.println();
  Serial.println("=== Khoi dong bo dieu khien rua xe IoT ===");
  Serial.printf("Device ID: %s | Firmware: %s\n", DEVICE_ID, FIRMWARE_VERSION);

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

  WiFi.mode(WIFI_STA);
  WiFi.setAutoReconnect(true);
  WiFi.begin(WIFI_SSID, WIFI_PASSWORD);
}

void loop() {
  esp_task_wdt_reset();
  ensureWifiConnected();
  updateStatusLed();

  // 1. Kiểm tra đồng hồ đếm ngược & nút dừng khẩn cấp khi đang rửa (độc lập với Wi-Fi)
  if (currentState == WashState::Washing) {
    if (isEmergencyButtonPressed()) {
      Serial.println("[ESTOP] Người dùng bấm nút dừng khẩn cấp tại khoang!");
      finishWash(false, "Bấm nút dừng khẩn cấp tại khoang");
    } else if ((millis() - washStartMs) >= washDurationMs) {
      Serial.println("[WASH] Đã hết thời lượng rửa -> ngắt relay.");
      finishWash(true, nullptr);
    }
  }

  // 2. Hỏi lệnh máy chủ định kỳ (kể cả khi đang rửa để kịp nhận lệnh STOP khẩn cấp)
  uint32_t now = millis();
  if (now - lastPollMs >= pollIntervalMs) {
    lastPollMs = now;
    pollServer();
  }

  delay(20);
}
