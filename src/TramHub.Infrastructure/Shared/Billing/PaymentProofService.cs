using System.Security.Cryptography;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Ai;
using TramHub.Infrastructure.Shared.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.Shared.Billing;

/// <summary>
/// Chủ đầu tư gửi ảnh chụp màn hình chuyển khoản cho hóa đơn gói dịch vụ: AI đọc ảnh, kiểm số tiền / mã hóa đơn / tài khoản nhận.
/// Khớp → mở tạm <see cref="PaymentProofRules.SoNgayLamViec"/> ngày làm việc chờ Super Admin đối soát; không khớp → chờ Super Admin.
/// AI KHÔNG ghi nhận thanh toán — tiền chỉ ghi nhận qua <see cref="BillingService.RecordPaymentAsync"/> (ngân hàng / xác nhận tay).
/// </summary>
public sealed class PaymentProofService
{
    public const long MaxBytes = 10 * 1024 * 1024;

    private readonly BillingService _billing;
    private readonly IAiVisionGateway _ai;
    private readonly StorageOptions _storage;
    private readonly ILogger<PaymentProofService> _log;

    public PaymentProofService(BillingService billing, IAiVisionGateway ai, StorageOptions storage, ILogger<PaymentProofService> log)
    {
        _billing = billing;
        _ai = ai;
        _storage = storage;
        _log = log;
    }

    public sealed record SubmitOutcome(PaymentProof Proof, bool MoTam, IReadOnlyList<string> Loi);

    public async Task<Core.Shared.ServiceResult<SubmitOutcome>> SubmitAsync(AppDbContext db, long invoiceId, Stream image, string nguoi, CancellationToken ct = default)
    {
        static Core.Shared.ServiceResult<SubmitOutcome> Fail(string m) => Core.Shared.ServiceResult<SubmitOutcome>.Fail(m);

        var inv = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (inv == null) return Fail("Không tìm thấy hóa đơn.");
        if (!inv.DangCho) return Fail("Hóa đơn này không còn chờ thanh toán.");
        var daGui = await db.PaymentProofs.Where(p => p.InvoiceId == inv.Id).Select(p => p.TrangThai).ToListAsync(ct);
        if (daGui.Contains(PaymentProofStatus.TamKichHoat)) return Fail("Gói đã được mở tạm, đang chờ đối soát — bạn không cần gửi thêm ảnh.");
        if (daGui.Count >= PaymentProofRules.SoAnhToiDaMoiHoaDon) return Fail("Bạn đã gửi đủ số ảnh cho hóa đơn này. Vui lòng chờ đối soát hoặc gọi hỗ trợ.");

        byte[] raw;
        using (var ms = new MemoryStream())
        {
            await image.CopyToAsync(ms, ct);
            if (ms.Length == 0) return Fail("Vui lòng chọn ảnh chụp màn hình chuyển khoản.");
            if (ms.Length > MaxBytes) return Fail("Ảnh quá lớn (tối đa 10 MB).");
            raw = ms.ToArray();
        }
        var sha = Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant();
        if (await db.PaymentProofs.IgnoreQueryFilters().AnyAsync(p => p.AnhSha256 == sha, ct))
            return Fail("Ảnh này đã được gửi trước đó.");

        ImageProcessResult img;
        using (var input = new MemoryStream(raw)) img = ImageProcessor.Process(input, 1600, 320, 85, 50_000_000);
        if (!img.Ok) return Fail(img.Error!);
        var jpeg = img.Large!.Jpeg;

        PaymentProofData? data = null;
        string? provider = null;
        try
        {
            var r = await _ai.ExtractAsync(PaymentProofPrompt.AiTask, jpeg, "image/jpeg", json => PaymentProofPrompt.Parse(json) != null, ct);
            if (r.Success) { data = PaymentProofPrompt.Parse(r.Json); provider = $"{r.Provider} {r.Model}".Trim(); }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "AI không đọc được ảnh chuyển khoản hóa đơn {Invoice}", inv.Ma);
        }

        var settings = await BillingService.SettingsAsync(db, ct);
        var loi = PaymentProofRules.Check(data, inv, settings);
        var chan = loi.Count == 0 ? await _billing.ProvisionBlockedAsync(db, inv, ct) : null;
        if (chan != null) loi.Add(chan);

        var rel = Path.Combine("payment-proofs", inv.TenantId.ToString(), DateTime.Now.ToString("yyyyMM"), Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + ".jpg");
        var full = _storage.Resolve(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, jpeg, ct);

        var proof = new PaymentProof
        {
            AnhPath = rel.Replace('\\', '/'),
            AnhSha256 = sha,
            SoTienDoc = data?.SoTien,
            NoiDungDoc = Cut(data?.NoiDung, 500),
            SoTaiKhoanDoc = Cut(data?.SoTaiKhoanNhan, 40),
            MaGiaoDichDoc = Cut(data?.MaGiaoDich, 100),
            AiNhaCungCap = Cut(provider, 100),
            KetQuaKiem = loi.Count == 0 ? null : Cut(string.Join("; ", loi), 500),
        };
        try
        {
            await _billing.AddProofAsync(db, inv, proof, khop: loi.Count == 0, nguoi, ct);
        }
        catch
        {
            TryDelete(full);
            throw;
        }
        return Core.Shared.ServiceResult<SubmitOutcome>.Success(new SubmitOutcome(proof, loi.Count == 0, loi));
    }

    /// <summary>Đường dẫn tuyệt đối của ảnh (người gọi đã kiểm quyền qua bộ lọc chủ đầu tư / Super Admin).</summary>
    public string? FilePath(PaymentProof p)
    {
        try
        {
            var full = _storage.Resolve(p.AnhPath);
            return File.Exists(full) ? full : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private void TryDelete(string full)
    {
        try { File.Delete(full); }
        catch (IOException ex) { _log.LogWarning(ex, "Không xóa được ảnh chuyển khoản {File}", full); }
    }

    private static string? Cut(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;
}

/// <summary>Báo tin khi lần mở tạm hết hạn (Web cài đặt: Zalo + email). Chỉ xếp hàng, người gọi tự SaveChanges.</summary>
public interface IPaymentProofNotifier
{
    Task ProvisionExpiredAsync(AppDbContext db, PaymentProof proof, CancellationToken ct = default);
}
