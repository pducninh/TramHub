using System.Globalization;
using System.Text.Json;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Billing;

/// <summary>Một giao dịch do dịch vụ đối soát ngân hàng báo về (đã chuyển về dạng chung, không phụ thuộc nhà cung cấp).</summary>
public sealed record BankTxInput(
    string Nguon,
    string MaNguon,
    bool LaTienVao,
    decimal SoTien,
    string? NoiDung,
    string? SoTaiKhoan,
    string? MaThamChieu,
    DateTime ThoiGian,
    string? TaiKhoanPhu = null);

public sealed record BankTxOutcome(BankTransaction Transaction, BillingService.PaymentOutcome? Payment);

/// <summary>
/// Tự đối soát chuyển khoản: lưu MỌI giao dịch nhận được (chặn nhận lặp theo mã giao dịch của nguồn), tìm mã hóa đơn
/// "THxxxxxx" trong nội dung và ghi nhận qua <see cref="BillingService.RecordPaymentAsync"/>. Không khớp được thì để
/// Super Admin xử lý tay ở trang Hóa đơn.
/// </summary>
public sealed class BankReconciler
{
    private readonly BillingService _billing;
    private readonly TimeProvider _clock;

    public BankReconciler(BillingService billing, TimeProvider clock)
    {
        _billing = billing;
        _clock = clock;
    }

    /// <param name="db">DbContext hệ thống (bỏ lọc chủ đầu tư).</param>
    public async Task<BankTxOutcome> ProcessAsync(AppDbContext db, BankTxInput input, CancellationToken ct = default)
    {
        var ma = Cut($"{input.Nguon}-{input.MaNguon}", 100)!;
        var existing = await db.BankTransactions.AsNoTracking().FirstOrDefaultAsync(x => x.MaGiaoDich == ma, ct);
        if (existing != null)
            return new BankTxOutcome(new BankTransaction { MaGiaoDich = ma, Nguon = input.Nguon, SoTien = input.SoTien, KetQua = BankTxResult.Trung, InvoiceId = existing.InvoiceId }, null);

        var tx = new BankTransaction
        {
            Nguon = Cut(input.Nguon, 30)!,
            MaGiaoDich = ma,
            SoTien = input.SoTien,
            NoiDung = Cut(input.NoiDung, 500),
            SoTaiKhoan = Cut(input.SoTaiKhoan, 32),
            MaThamChieu = Cut(input.MaThamChieu, 100),
            ThoiGianGiaoDich = input.ThoiGian,
            NhanLuc = _clock.GetLocalNow().DateTime,
        };
        db.BankTransactions.Add(tx);

        var s = await BillingService.SettingsAsync(db, ct);
        if (!input.LaTienVao || input.SoTien <= 0)
        {
            tx.KetQua = BankTxResult.BoQua;
            tx.GhiChu = "Không phải tiền vào.";
        }
        else if (!string.IsNullOrWhiteSpace(s.SoTaiKhoan) && !string.IsNullOrWhiteSpace(input.SoTaiKhoan)
                 && !Digits(s.SoTaiKhoan).Equals(Digits(input.SoTaiKhoan), StringComparison.Ordinal))
        {
            tx.KetQua = BankTxResult.BoQua;
            tx.GhiChu = "Không phải tài khoản nhận phí dịch vụ.";
        }
        else if (BillingRules.ExtractInvoiceCode(input.NoiDung) is not { } code)
        {
            tx.KetQua = BankTxResult.KhongThayMa;
        }
        else
        {
            tx.MaHoaDon = code;
            var inv = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Ma == code, ct);
            if (inv == null) tx.KetQua = BankTxResult.KhongThayHoaDon;
            else
            {
                tx.InvoiceId = inv.Id;
                tx.TenantId = inv.TenantId;
                if (!inv.DangCho) tx.KetQua = BankTxResult.HoaDonKhongCho;
                else
                {
                    // Thanh toán và giao dịch ngân hàng lưu cùng một lần SaveChanges (trong RecordPaymentAsync).
                    tx.KetQua = BankTxResult.DaGhiNhan;
                    var r = await _billing.RecordPaymentAsync(db, inv.Id, input.SoTien, PaymentSource.NganHang, ma, input.NoiDung,
                        $"Ngân hàng ({input.Nguon})", ct: ct);
                    if (r.Ok) return new BankTxOutcome(tx, r.Value);
                    tx.KetQua = BankTxResult.Loi;
                    tx.GhiChu = Cut(r.Error, 500);
                }
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(tx).State = EntityState.Detached;
            if (!await db.BankTransactions.AsNoTracking().AnyAsync(x => x.MaGiaoDich == ma, ct)) throw;
            // Nguồn gửi lặp cùng lúc: lượt kia đã lưu.
            db.Entry(tx).State = EntityState.Detached;
            tx.KetQua = BankTxResult.Trung;
        }
        return new BankTxOutcome(tx, null);
    }

    private static string Digits(string s) => new(s.Where(char.IsAsciiDigit).ToArray());

    private static string? Cut(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;

    /// <summary>
    /// SePay: { id, gateway, transactionDate "yyyy-MM-dd HH:mm:ss", accountNumber, code, content, transferType "in"/"out",
    /// transferAmount, referenceCode, description }.
    /// </summary>
    public static BankTxInput? ParseSePay(JsonElement e, string nguon)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var id = Str(e, "id");
        if (string.IsNullOrWhiteSpace(id)) return null;
        var amount = e.TryGetProperty("transferAmount", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetDecimal()
            : decimal.TryParse(Str(e, "transferAmount"), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0;
        var time = DateTime.TryParseExact(Str(e, "transactionDate"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t : DateTime.Now;
        // "code" là mã thanh toán SePay tự nhận diện (nếu đã cấu hình tiền tố) — ghép vào nội dung để tìm mã hóa đơn.
        var noiDung = string.Join(" ", new[] { Str(e, "content"), Str(e, "code") }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return new BankTxInput(
            Nguon: nguon,
            MaNguon: id,
            LaTienVao: string.Equals(Str(e, "transferType"), "in", StringComparison.OrdinalIgnoreCase),
            SoTien: amount,
            NoiDung: noiDung,
            SoTaiKhoan: Str(e, "accountNumber"),
            MaThamChieu: Str(e, "referenceCode"),
            ThoiGian: time,
            TaiKhoanPhu: Str(e, "subAccount"));
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            }
            : null;
}
