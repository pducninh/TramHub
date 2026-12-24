<#
.SYNOPSIS
  Ký chương trình ESP32 tủ rửa xe để cập nhật từ xa (trang Super Admin → Chương trình tủ).

.DESCRIPTION
  Chạy trên MÁY CỦA BẠN, không chạy trên máy chủ. Khóa riêng (khoa-rieng.pem) là thứ duy nhất cho phép nạp chương trình
  vào mọi tủ: giữ kỹ, sao lưu ra USB riêng, KHÔNG chép lên máy chủ, KHÔNG đưa vào git.
  Mất khóa riêng: tạo cặp khóa mới rồi nạp dây lại từng tủ (tủ chỉ tin khóa công khai đã nạp sẵn).

  Cần openssl (có sẵn trong Git for Windows: C:\Program Files\Git\usr\bin\openssl.exe).

.EXAMPLE
  .\tools\ky-chuong-trinh.ps1 -TaoKhoa
  Tạo cặp khóa lần đầu, in khóa công khai để dán vào appsettings máy chủ và vào tệp .ino.

.EXAMPLE
  .\tools\ky-chuong-trinh.ps1 -Tep "D:\build\esp32-carwash.ino.bin"
  Tạo tệp chữ ký esp32-carwash.ino.bin.sig bên cạnh, rồi tải cả hai lên trang Chương trình tủ.
#>
param(
    [switch]$TaoKhoa,
    [string]$Tep,
    [string]$ThuMucKhoa = (Join-Path $env:USERPROFILE "TramHub-khoa-ky")
)

$ErrorActionPreference = "Stop"

function Find-OpenSsl {
    $cmd = Get-Command openssl -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($p in @("C:\Program Files\Git\usr\bin\openssl.exe", "C:\Program Files\Git\mingw64\bin\openssl.exe")) {
        if (Test-Path $p) { return $p }
    }
    throw "Không tìm thấy openssl. Cài Git for Windows (https://git-scm.com) rồi chạy lại."
}

$openssl = Find-OpenSsl
$khoaRieng = Join-Path $ThuMucKhoa "khoa-rieng.pem"
$khoaCongKhai = Join-Path $ThuMucKhoa "khoa-cong-khai.pem"

function Invoke-OpenSsl([string[]]$arguments) {
    & $openssl @arguments
    if ($LASTEXITCODE -ne 0) { throw "openssl báo lỗi (mã $LASTEXITCODE)." }
}

if ($TaoKhoa) {
    if (Test-Path $khoaRieng) {
        throw "Đã có khóa ở $khoaRieng. Tạo khóa mới sẽ làm mọi tủ đang chạy KHÔNG nhận bản cập nhật nữa. Muốn thật sự đổi khóa thì tự xóa thư mục đó trước."
    }
    New-Item -ItemType Directory -Force -Path $ThuMucKhoa | Out-Null
    Invoke-OpenSsl @("ecparam", "-name", "prime256v1", "-genkey", "-noout", "-out", $khoaRieng)
    Invoke-OpenSsl @("ec", "-in", $khoaRieng, "-pubout", "-out", $khoaCongKhai)

    $lines = Get-Content $khoaCongKhai | Where-Object { $_.Trim() -ne "" }
    $json = ($lines -join "\n") + "\n"
    $ino = ($lines | ForEach-Object { "  `"$_\n`"" }) -join "`n"

    Write-Host ""
    Write-Host "Đã tạo cặp khóa trong $ThuMucKhoa" -ForegroundColor Green
    Write-Host "  khoa-rieng.pem      : GIỮ BÍ MẬT, sao lưu ra USB riêng, không chép lên máy chủ." -ForegroundColor Yellow
    Write-Host "  khoa-cong-khai.pem  : dán vào hai nơi dưới đây."
    Write-Host ""
    Write-Host "1) appsettings.Production.json trên máy chủ, mục CarWash:" -ForegroundColor Cyan
    Write-Host "   `"FirmwarePublicKeyPem`": `"$json`""
    Write-Host ""
    Write-Host "2) Tệp esp32-carwash.ino, thay dòng FIRMWARE_PUBLIC_KEY_PEM = nullptr; bằng:" -ForegroundColor Cyan
    Write-Host "const char* FIRMWARE_PUBLIC_KEY_PEM ="
    Write-Host "$ino;"
    Write-Host ""
    Write-Host "Sau đó nạp dây MỘT lần cho từng tủ bản có khóa này (bảng phân vùng Minimal SPIFFS 1.9MB APP with OTA)."
    exit 0
}

if ([string]::IsNullOrWhiteSpace($Tep)) {
    Get-Help $MyInvocation.MyCommand.Path -Detailed
    exit 1
}

if (-not (Test-Path $khoaRieng)) { throw "Chưa có khóa riêng ở $khoaRieng. Chạy với -TaoKhoa trước (hoặc -ThuMucKhoa chỉ tới USB chứa khóa)." }
$tepBin = (Resolve-Path $Tep).Path
if ([IO.Path]::GetExtension($tepBin) -ne ".bin") { throw "Chọn tệp .bin (Arduino IDE: Sketch → Export Compiled Binary)." }
$dau = [IO.File]::ReadAllBytes($tepBin)[0]
if ($dau -ne 0xE9) { throw "Tệp này không phải chương trình ESP32. Chọn tệp .ino.bin (KHÔNG chọn .bootloader.bin, .partitions.bin hay .merged.bin)." }

$tepChuKy = "$tepBin.sig"
Invoke-OpenSsl @("dgst", "-sha256", "-sign", $khoaRieng, "-out", $tepChuKy, $tepBin)
Invoke-OpenSsl @("dgst", "-sha256", "-verify", $khoaCongKhai, "-signature", $tepChuKy, $tepBin) | Out-Null

$sha = (Get-FileHash -Algorithm SHA256 $tepBin).Hash.ToLowerInvariant()
Write-Host ""
Write-Host "Đã ký xong." -ForegroundColor Green
Write-Host "  Chương trình : $tepBin ($((Get-Item $tepBin).Length) byte)"
Write-Host "  Chữ ký       : $tepChuKy"
Write-Host "  SHA-256      : $sha"
Write-Host "Tải cả hai tệp lên trang Super Admin → Chương trình tủ, nhập đúng phiên bản FIRMWARE_VERSION trong .ino."
