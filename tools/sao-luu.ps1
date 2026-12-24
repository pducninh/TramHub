<#
  Sao lưu hằng ngày: CSDL SQL Server + 3 thư mục dữ liệu trong App_Data
  (receipts = ảnh phiếu, station-photos = ảnh trạm, pos-photos = ảnh món + logo quán, dp-keys = khóa giải mã khóa AI).
  Thiếu một trong bốn thứ này là KHÔNG khôi phục được hệ thống đầy đủ.

  Chạy tay:
    powershell -ExecutionPolicy Bypass -File tools\sao-luu.ps1 -AppData "D:\web\tramhub\App_Data" -Dich "E:\SaoLuu\TramHub"
  Lên lịch (Task Scheduler, 2 giờ sáng mỗi ngày, chạy bằng tài khoản có quyền sysadmin hoặc db_backupoperator):
    schtasks /Create /TN "SaoLuuTramHub" /SC DAILY /ST 02:00 /RU SYSTEM /TR "powershell -ExecutionPolicy Bypass -File D:\web\tramhub\tools\sao-luu.ps1 -AppData D:\web\tramhub\App_Data -Dich E:\SaoLuu\TramHub"

  Lưu ý:
  - Lệnh BACKUP DATABASE do dịch vụ SQL Server ghi tệp → tài khoản chạy SQL Server phải có quyền ghi vào thư mục -Dich.
  - Hosting chia sẻ không cho BACKUP ra ổ đĩa: dùng chức năng sao lưu CSDL của bảng điều khiển hosting,
    còn App_Data tải về bằng FTP (vẫn bắt buộc gồm đủ 3 thư mục trên).
  - Nên chép thư mục -Dich sang nơi khác máy chủ (Google Drive, OneDrive, ổ ngoài) — sao lưu nằm cùng máy là chưa an toàn.
  - Đăng nhập SQL bằng mật khẩu: đặt biến môi trường TRAMHUB_SQL_PASSWORD (không ghi mật khẩu vào tệp này).
#>
param(
    [string]$Server = ".\SQLEXPRESS",
    [string]$Database = "TramHub",
    [Parameter(Mandatory = $true)][string]$AppData,
    [Parameter(Mandatory = $true)][string]$Dich,
    [int]$GiuNgay = 30,
    [string]$SqlUser = ""
)

$ErrorActionPreference = "Stop"
$moc = Get-Date -Format "yyyyMMdd-HHmm"
$nhatKy = Join-Path $Dich "sao-luu.log"

function Write-NhatKy([string]$noiDung) {
    $dong = "{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $noiDung
    Write-Output $dong
    Add-Content -Path $nhatKy -Value $dong -Encoding utf8
}

if (-not (Test-Path $Dich)) { New-Item -ItemType Directory -Force -Path $Dich | Out-Null }

try {
    # 1. CSDL
    $tepBak = Join-Path $Dich "$Database-$moc.bak"
    $sql = "BACKUP DATABASE [$Database] TO DISK = N'$tepBak' WITH COPY_ONLY, COMPRESSION, CHECKSUM, INIT"
    $thamSo = @("-S", $Server, "-b", "-I", "-Q", $sql)
    if ($SqlUser) {
        if (-not $env:TRAMHUB_SQL_PASSWORD) { throw "Thiếu biến môi trường TRAMHUB_SQL_PASSWORD cho tài khoản $SqlUser." }
        $thamSo += @("-U", $SqlUser, "-P", $env:TRAMHUB_SQL_PASSWORD)
    } else {
        $thamSo += "-E"
    }
    & sqlcmd @thamSo | Out-Null
    if ($LASTEXITCODE -ne 0) {
        # SQL Express bản cũ không hỗ trợ COMPRESSION → thử lại không nén.
        $thamSo[5] = $sql -replace "COMPRESSION, ", ""
        & sqlcmd @thamSo | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "sqlcmd BACKUP DATABASE lỗi (mã $LASTEXITCODE)." }
    }
    Write-NhatKy "Đã sao lưu CSDL: $tepBak"

    # 2. Dữ liệu App_Data
    $thuMuc = @("receipts", "station-photos", "pos-photos", "payment-proofs", "firmware", "dp-keys") |
        ForEach-Object { Join-Path $AppData $_ } |
        Where-Object { Test-Path $_ }
    if ($thuMuc.Count -eq 0) { throw "Không thấy thư mục dữ liệu nào trong $AppData." }
    if (-not (Test-Path (Join-Path $AppData "dp-keys"))) {
        Write-NhatKy "CẢNH BÁO: thiếu App_Data\dp-keys — mất thư mục này là mất khả năng giải mã khóa AI."
    }
    $tepZip = Join-Path $Dich "App_Data-$moc.zip"
    Compress-Archive -Path $thuMuc -DestinationPath $tepZip -CompressionLevel Optimal -Force
    Write-NhatKy "Đã sao lưu App_Data: $tepZip"

    # 3. Xóa bản cũ
    $han = (Get-Date).AddDays(-$GiuNgay)
    Get-ChildItem -Path $Dich -File |
        Where-Object { ($_.Extension -in ".bak", ".zip") -and $_.LastWriteTime -lt $han } |
        ForEach-Object {
            Remove-Item -LiteralPath $_.FullName -Force -Confirm:$false
            Write-NhatKy "Đã xóa bản cũ: $($_.Name)"
        }
    exit 0
}
catch {
    Write-NhatKy "LỖI: $($_.Exception.Message)"
    exit 1
}
