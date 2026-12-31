using System.Security.Cryptography;
using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Loyalty;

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
            else
            {
                var stationCode = row.MaTram.Trim();
                outcome.UnknownStations[stationCode] = outcome.UnknownStations.GetValueOrDefault(stationCode) + 1;
                outcome.Errors.Add($"Dòng {row.RowNumber}: mã trạm {stationCode} chưa khai báo trong tài khoản này — thêm trạm rồi nhập lại file.");
            }
        }

        var penaltyRows = new List<(SessionPenaltyRow Row, Station Station)>();
        foreach (var row in parsed.PhatQuaGioRows)
        {
            var code = row.MaTram.Trim().ToUpperInvariant();
            if (stations.TryGetValue(code, out var st)) penaltyRows.Add((row, st));
            else
            {
                var stationCode = row.MaTram.Trim();
                outcome.UnknownStations[stationCode] = outcome.UnknownStations.GetValueOrDefault(stationCode) + 1;
                outcome.Errors.Add($"Dòng {row.RowNumber}: mã trạm {stationCode} chưa khai báo trong tài khoản này — thêm trạm rồi nhập lại file.");
            }
        }

        // Phiên đã có (kiểm toàn nền tảng — mã phiên là duy nhất).
        var existing = new Dictionary<string, (int TenantId, int StationId)>();
        var sessionIds = rows.Select(r => r.Row.MaPhien)
            .Concat(penaltyRows.Select(r => r.Row.MaPhien))
            .Distinct()
            .ToArray();
        foreach (var chunk in sessionIds.Chunk(500))
        {
            var found = await _db.ChargingSessions.IgnoreQueryFilters()
                .Where(s => chunk.Contains(s.MaPhien))
                .Select(s => new { s.MaPhien, s.TenantId, s.StationId })
                .ToListAsync(ct);
            foreach (var f in found) existing[f.MaPhien] = (f.TenantId, f.StationId);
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
            SoDong = parsed.Rows.Count + parsed.PhatQuaGioRows.Count + parsed.Errors.Count,
            NguoiNhapId = _tenant.UserId,
            NguoiNhapTen = _tenant.UserName,
        };

        var added = new List<ChargingSession>();
        foreach (var (row, st) in rows)
        {
            if (existing.TryGetValue(row.MaPhien, out var owner))
            {
                if (owner.TenantId == tenantId) batch.SoTrung++;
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
                ThieuKwh = row.ThieuKwh,
                TongTien = row.TongTien,
                MaPhienKhopGio = SessionIdDecoder.StartTimeMatches(row.MaPhien, row.BatDau) == true,
                ImportBatch = batch,
            });
        }

        var addedById = added.ToDictionary(s => s.MaPhien, StringComparer.Ordinal);
        var existingPenaltyIds = penaltyRows.Select(r => r.Row.MaPhien)
            .Where(id => !addedById.ContainsKey(id)
                && existing.TryGetValue(id, out var owner)
                && owner.TenantId == tenantId)
            .Distinct()
            .ToArray();
        var existingPenaltySessions = new Dictionary<string, ChargingSession>(StringComparer.Ordinal);
        foreach (var chunk in existingPenaltyIds.Chunk(500))
        {
            var found = await _db.ChargingSessions
                .Where(s => s.TenantId == tenantId && chunk.Contains(s.MaPhien))
                .ToListAsync(ct);
            foreach (var session in found) existingPenaltySessions[session.MaPhien] = session;
        }

        var appliedPenaltyRows = 0;
        var invalidPenaltyRows = 0;
        var penaltySessionsUpdated = 0;
        var totalPenalty = 0m;
        foreach (var group in penaltyRows.GroupBy(r => r.Row.MaPhien, StringComparer.Ordinal))
        {
            var stationsForSession = group.Select(r => r.Station.Id).Distinct().ToArray();
            if (stationsForSession.Length != 1)
            {
                invalidPenaltyRows += group.Count();
                outcome.Errors.Add($"Dòng {group.First().Row.RowNumber}: mã trạm của các dòng phí quá giờ cùng mã phiên không khớp — không ghi nhận.");
                continue;
            }

            var sessionId = group.Key;
            if (existing.TryGetValue(sessionId, out var owner) && owner.TenantId != tenantId)
            {
                invalidPenaltyRows += group.Count();
                outcome.Errors.Add($"Dòng {group.First().Row.RowNumber}: mã phiên {sessionId} đã được ghi nhận ở tài khoản khác — không cập nhật phí.");
                continue;
            }

            ChargingSession? session = null;
            if (!addedById.TryGetValue(sessionId, out session)
                && !existingPenaltySessions.TryGetValue(sessionId, out session))
            {
                invalidPenaltyRows += group.Count();
                outcome.Errors.Add($"Dòng {group.First().Row.RowNumber}: không tìm thấy phiên sạc cùng mã để ghi nhận phí quá giờ — nhập file có phiên sạc tương ứng trước.");
                continue;
            }

            var stationId = stationsForSession[0];
            if (session.StationId != stationId
                || (existing.TryGetValue(sessionId, out owner) && owner.TenantId == tenantId && owner.StationId != stationId))
            {
                invalidPenaltyRows += group.Count();
                outcome.Errors.Add($"Dòng {group.First().Row.RowNumber}: mã trạm của phí quá giờ không khớp với phiên sạc — không ghi nhận.");
                continue;
            }

            var amount = group.Sum(r => r.Row.TienPhatQuaGio);
            session.TienPhatQuaGio = amount;
            appliedPenaltyRows += group.Count();
            penaltySessionsUpdated++;
            totalPenalty += amount;
        }

        if (appliedPenaltyRows > 0)
            outcome.Warnings.Add($"Đã ghi nhận {appliedPenaltyRows} dòng phí quá giờ cho {penaltySessionsUpdated} phiên, tổng {totalPenalty:N0}đ.");

        batch.SoMoi = added.Count;
        batch.SoLoi = parsed.Errors.Count + outcome.UnknownStations.Values.Sum()
                      + rows.Count(r => existing.TryGetValue(r.Row.MaPhien, out var owner) && owner.TenantId != tenantId)
                      + invalidPenaltyRows;
        batch.TongKwhMoi = added.Sum(s => s.Kwh);
        if (added.Count > 0)
        {
            batch.TuNgay = added.Min(s => s.BatDau);
            batch.DenNgay = added.Max(s => s.BatDau);
        }
        var allDetails = outcome.Errors.Select(e => $"Lỗi: {e}")
            .Concat(outcome.Warnings.Select(w => $"Cảnh báo: {w}"))
            .ToList();
        var detail = allDetails.Take(MaxDetailLines).ToList();
        if (allDetails.Count > MaxDetailLines)
            detail.Add($"Đã lược bớt {allDetails.Count - MaxDetailLines} mục chi tiết do vượt giới hạn lưu.");
        batch.ChiTiet = detail.Count == 0 ? null : string.Join('\n', detail);

        _db.ImportBatches.Add(batch);
        _db.ChargingSessions.AddRange(added);
        _db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            UserId = _tenant.UserId,
            UserName = _tenant.UserName,
            HanhDong = "Nhập Excel phiên sạc",
            ChiTiet = $"{batch.TenFile}: {batch.SoMoi} mới, {batch.SoTrung} đã có, {batch.SoLoi} lỗi"
                + (appliedPenaltyRows > 0 ? $", {appliedPenaltyRows} dòng phí quá giờ ({totalPenalty:N0}đ)" : string.Empty),
        });
        await _db.SaveChangesAsync(ct);

        outcome.Batch = batch;
        outcome.DoiSoat = await ClaimReconciler.ReconcileAsync(_db, tenantId, ct);
        await DriverChargeReconciler.MatchAsync(_db, tenantId, DateTime.Now, ct);
        return outcome;
    }
}
