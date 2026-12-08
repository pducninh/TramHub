using System.Security.Cryptography;
using EVStation.Core.Entities;
using EVStation.Core.Import;
using EVStation.Core.Sessions;
using EVStation.Core.Tenancy;
using EVStation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Services;

public sealed class ImportOutcome
{
    public string? FatalError { get; set; }
    public ImportBatch? Batch { get; set; }
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();

    /// <summary>Mã trạm có trong file nhưng chưa khai báo ở tài khoản này (kèm số phiên).</summary>
    public Dictionary<string, int> UnknownStations { get; } = new();

    /// <summary>Kết quả đối soát phiếu tích điểm chạy ngay sau khi nhập.</summary>
    public ReconcileSummary DoiSoat { get; set; } = new();
}

/// <summary>
/// Nhập file Excel phiên sạc. Nhập lại cùng file không sinh trùng (khóa duy nhất MaPhien);
/// chỉ nhận phiên của trạm thuộc chủ đầu tư đang đăng nhập.
/// </summary>
public sealed class SessionImportService
{
    private const int MaxDetailLines = 300;
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;

    public SessionImportService(AppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<ImportOutcome> ImportExcelAsync(Stream file, string fileName, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        ms.Position = 0;
        var sha = Convert.ToHexString(SHA256.HashData(ms.ToArray())).ToLowerInvariant();

        var parsed = ExcelSessionParser.Parse(ms);
        if (parsed.FatalError != null)
            return new ImportOutcome { FatalError = parsed.FatalError };

        return await ImportRowsAsync(parsed, fileName, sha, ct);
    }

    public async Task<ImportOutcome> ImportRowsAsync(SessionParseResult parsed, string fileName, string sha256, CancellationToken ct = default)
    {
        var tenantId = _tenant.TenantId
            ?? throw new InvalidOperationException("Chỉ tài khoản thuộc chủ đầu tư mới nhập được file phiên sạc.");

        var outcome = new ImportOutcome();
        outcome.Errors.AddRange(parsed.Errors.Select(e => e.Message));
        outcome.Warnings.AddRange(parsed.Warnings.Select(w => w.Message));

        var stations = await _db.Stations
            .Where(s => s.TenantId == tenantId)
            .ToDictionaryAsync(s => s.MaTram.Trim().ToUpperInvariant(), ct);

        // Phiên của trạm chưa khai báo → không nhập, gom theo mã trạm.
        var rows = new List<(SessionRow Row, Station Station)>();
        foreach (var row in parsed.Rows)
        {
            var code = row.MaTram.Trim().ToUpperInvariant();
            if (stations.TryGetValue(code, out var st)) rows.Add((row, st));
            else outcome.UnknownStations[row.MaTram.Trim()] = outcome.UnknownStations.GetValueOrDefault(row.MaTram.Trim()) + 1;
        }
        foreach (var (code, count) in outcome.UnknownStations)
            outcome.Errors.Add($"Mã trạm {code} ({count} phiên): chưa khai báo trong tài khoản này — vào mục Trạm sạc để thêm rồi nhập lại file.");

        // Phiên đã có (kiểm toàn nền tảng — mã phiên là duy nhất).
        var existing = new Dictionary<string, int>();
        foreach (var chunk in rows.Select(r => r.Row.MaPhien).Chunk(500))
        {
            var found = await _db.ChargingSessions.IgnoreQueryFilters()
                .Where(s => chunk.Contains(s.MaPhien))
                .Select(s => new { s.MaPhien, s.TenantId })
                .ToListAsync(ct);
            foreach (var f in found) existing[f.MaPhien] = f.TenantId;
        }

        var chargerKeys = (await _db.Chargers
                .Where(c => c.TenantId == tenantId)
                .Select(c => new { c.StationId, c.Model })
                .ToListAsync(ct))
            .Select(c => (c.StationId, c.Model.ToUpperInvariant()))
            .ToHashSet();

        var batch = new ImportBatch
        {
            TenantId = tenantId,
            TenFile = Path.GetFileName(fileName),
            Sha256 = sha256,
            SoDong = parsed.Rows.Count + parsed.Errors.Count,
            NguoiNhapId = _tenant.UserId,
            NguoiNhapTen = _tenant.UserName,
        };

        var added = new List<ChargingSession>();
        foreach (var (row, st) in rows)
        {
            if (existing.TryGetValue(row.MaPhien, out var ownerTenant))
            {
                if (ownerTenant == tenantId) batch.SoTrung++;
                else outcome.Errors.Add($"Dòng {row.RowNumber}: mã phiên {row.MaPhien} đã được ghi nhận ở tài khoản khác — không nhập.");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(row.Model) && chargerKeys.Add((st.Id, row.Model.ToUpperInvariant())))
                _db.Chargers.Add(new Charger { TenantId = tenantId, StationId = st.Id, Model = row.Model });

            added.Add(new ChargingSession
            {
                TenantId = tenantId,
                StationId = st.Id,
                MaPhien = row.MaPhien,
                Loai = row.Loai,
                Model = row.Model,
                BatDau = row.BatDau,
                Dung = row.Dung,
                KetThuc = row.KetThuc,
                Kwh = row.Kwh,
                TongTien = row.TongTien,
                MaPhienKhopGio = SessionIdDecoder.StartTimeMatches(row.MaPhien, row.BatDau) == true,
                ImportBatch = batch,
            });
        }

        batch.SoMoi = added.Count;
        batch.SoLoi = parsed.Errors.Count + outcome.UnknownStations.Values.Sum()
                      + rows.Count(r => existing.TryGetValue(r.Row.MaPhien, out var t) && t != tenantId);
        batch.TongKwhMoi = added.Sum(s => s.Kwh);
        if (added.Count > 0)
        {
            batch.TuNgay = added.Min(s => s.BatDau);
            batch.DenNgay = added.Max(s => s.BatDau);
        }
        var detail = outcome.Errors.Concat(outcome.Warnings).Take(MaxDetailLines).ToList();
        batch.ChiTiet = detail.Count == 0 ? null : string.Join('\n', detail);

        _db.ImportBatches.Add(batch);
        _db.ChargingSessions.AddRange(added);
        _db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            UserId = _tenant.UserId,
            UserName = _tenant.UserName,
            HanhDong = "Nhập Excel phiên sạc",
            ChiTiet = $"{batch.TenFile}: {batch.SoMoi} mới, {batch.SoTrung} đã có, {batch.SoLoi} lỗi",
        });
        await _db.SaveChangesAsync(ct);

        outcome.Batch = batch;
        outcome.DoiSoat = await ClaimReconciler.ReconcileAsync(_db, tenantId, ct);
        return outcome;
    }
}
