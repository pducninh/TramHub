using System.Security.Cryptography;
using System.Text.Json;
using EVStation.Core.Claims;
using EVStation.Core.Entities;
using EVStation.Core.Points;
using EVStation.Core.Sessions;
using EVStation.Core.Tenancy;
using EVStation.Core.Text;
using EVStation.Core.Zalo;
using EVStation.Infrastructure.Ai;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QRCoder;

namespace EVStation.Infrastructure.Zalo;

/// <summary>Bản nháp phiếu gửi qua Zalo đang chờ khách nhắn SĐT / xác nhận (lưu ở ZaloFollower.DuLieuTam).</summary>
public sealed class ZaloClaimDraft
{
    public string TempFile { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public string? AiJson { get; set; }
    public string? AiProvider { get; set; }
    public string? AiModel { get; set; }
    public ReceiptData Receipt { get; set; } = new();
    public string? Phone { get; set; }
}

/// <summary>Bước đổi quà đang dở trên Zalo (lưu ở ZaloFollower.DuLieuTam): danh sách quà đã đánh số, quà đã chọn.</summary>
public sealed class ZaloRewardPick
{
    public List<int> RewardIds { get; set; } = new();
    public int? RewardId { get; set; }
}

/// <summary>
/// Xử lý một sự kiện Zalo OA: khách gửi ảnh phiếu, nhắn SĐT, xác nhận, tra điểm / quà / mã, lấy OTP,
/// liên kết tài khoản; nhân viên xem báo cáo. Chạy trong tác vụ nền (webhook chỉ lưu sự kiện).
/// </summary>
public sealed class ZaloConversationService
{
    public static readonly TimeSpan DraftLifetime = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan RewardPickLifetime = TimeSpan.FromMinutes(10);
    private const int MaxWrongLinkPerHour = 5;

    private readonly ZaloSender _sender;
    private readonly IReceiptReader _reader;
    private readonly ClaimService _claims;
    private readonly CustomerAccountService _accounts;
    private readonly RedemptionService _redemptions;
    private readonly ZaloOptions _options;
    private readonly StorageOptions _storage;
    private readonly ILogger<ZaloConversationService> _log;

    public ZaloConversationService(ZaloSender sender, IReceiptReader reader, ClaimService claims, CustomerAccountService accounts,
        RedemptionService redemptions, ZaloOptions options, StorageOptions storage, ILogger<ZaloConversationService> log)
    {
        _sender = sender;
        _reader = reader;
        _claims = claims;
        _accounts = accounts;
        _redemptions = redemptions;
        _options = options;
        _storage = storage;
        _log = log;
    }

    public async Task ProcessAsync(AppDbContext db, ZaloInbound inbound, CancellationToken ct = default)
    {
        var ev = ZaloEvent.Parse(inbound.NoiDungJson);
        if (ev == null || ev.FromOa || string.IsNullOrEmpty(ev.UserId)) return;
        var oa = await db.ZaloOas.FirstOrDefaultAsync(o => o.Id == inbound.ZaloOaId, ct);
        if (oa == null || !oa.DangBat) return;

        var f = await db.ZaloFollowers.FirstOrDefaultAsync(x => x.ZaloOaId == oa.Id && x.ZaloUserId == ev.UserId, ct);
        if (f == null)
        {
            f = new ZaloFollower { ZaloOaId = oa.Id, ZaloUserId = ev.UserId };
            db.ZaloFollowers.Add(f);
        }
        if (ev.EventName == "unfollow")
        {
            f.DangQuanTam = false;
            await db.SaveChangesAsync(ct);
            return;
        }
        f.DangQuanTam = true;
        f.TuongTacCuoi = inbound.NhanLuc;
        if (!string.IsNullOrWhiteSpace(ev.InfoName)) f.TenHienThi = Cut(ev.InfoName, 150);
        await db.SaveChangesAsync(ct);

        var ctx = new Ctx(db, oa, f, ct);
        if (ev.EventName != "user_send_text" && ZaloStates.IsReward(f.TrangThai))
        {
            ClearState(f); // khách chuyển sang việc khác (gửi ảnh…) → bỏ bước đổi quà đang dở
            await db.SaveChangesAsync(ct);
        }
        switch (ev.EventName)
        {
            case "follow":
                await HelpAsync(ctx);
                break;
            case "user_submit_info":
                await SharedPhoneAsync(ctx, ev.InfoPhone, ev.InfoName);
                break;
            case "user_send_image":
                if (ev.ImageUrl != null) await ImageAsync(ctx, ev.ImageUrl);
                break;
            case "user_send_file":
            case "user_send_gif":
            case "user_send_sticker":
                await ReplyAsync(ctx, "Vui lòng gửi ẢNH chụp màn hình chi tiết phiên sạc (dạng ảnh, không gửi tệp) để tích điểm.");
                break;
            case "user_send_text":
                await TextAsync(ctx, ev.Text);
                break;
        }
    }

    private sealed record Ctx(AppDbContext Db, ZaloOa Oa, ZaloFollower F, CancellationToken Ct);

    // ---------------------------------------------------------------- tin chữ

    private async Task TextAsync(Ctx c, string? text)
    {
        var cmd = ZaloCommandParser.Parse(text);
        var state = ActiveState(c.F);
        if (ZaloStates.IsReward(state))
        {
            if (await RewardStepAsync(c, state!, cmd, text)) return;
            ClearState(c.F); // nhắn việc khác → thôi đổi quà, xử lý tin như bình thường
            await c.Db.SaveChangesAsync(c.Ct);
            state = null;
        }
        // Số menu 1–6. Khi đang chờ xác nhận phiếu, "1" vẫn là XÁC NHẬN (không phải mục 1 của menu).
        if (!(state == ZaloStates.ChoXacNhanPhieu && cmd.Kind == ZaloCommandKind.XacNhan)
            && ZaloMenu.Choice(text, c.F.UserId != null) is { } chon)
            cmd = new ZaloCommand(chon);
        switch (cmd.Kind)
        {
            case ZaloCommandKind.SoDienThoai when state != null:
                await PhoneForDraftAsync(c, cmd.Value!);
                return;
            case ZaloCommandKind.SoDienThoai:
                c.F.SoDienThoaiTam = cmd.Value;
                await c.Db.SaveChangesAsync(c.Ct);
                await ReplyAsync(c, $"Đã ghi nhận số {Masking.Phone(cmd.Value)}. Gửi ảnh chụp chi tiết phiên sạc vào đây để tích điểm.\n" +
                                    "(Để xem điểm và đổi quà, bấm \"Chia sẻ\" số điện thoại khi được hỏi.)");
                return;
            case ZaloCommandKind.XacNhan when state == ZaloStates.ChoXacNhanPhieu:
                await ConfirmDraftAsync(c);
                return;
            case ZaloCommandKind.Huy when state != null:
                DiscardDraft(c.F);
                await c.Db.SaveChangesAsync(c.Ct);
                await ReplyAsync(c, "Đã hủy phiếu đang gửi.");
                return;
            case ZaloCommandKind.Diem:
                await WalletsAsync(c);
                return;
            case ZaloCommandKind.Qua:
                await RewardsAsync(c);
                return;
            case ZaloCommandKind.Ma:
                await CodesAsync(c);
                return;
            case ZaloCommandKind.Otp:
                await OtpAsync(c);
                return;
            case ZaloCommandKind.LienKet:
                await LinkCodeAsync(c, cmd.Value);
                return;
            case ZaloCommandKind.HuyLienKet:
                c.F.CustomerId = null;
                c.F.UserId = null;
                c.F.SoDienThoaiTam = null;
                await c.Db.SaveChangesAsync(c.Ct);
                await ReplyAsync(c, "Đã hủy liên kết Zalo này với tài khoản tích điểm.");
                return;
            case ZaloCommandKind.BaoCao when c.F.UserId != null:
                await ReportAsync(c);
                return;
            case ZaloCommandKind.CachTichDiem:
                await ReplyAsync(c, ZaloText.Guide(c.Oa.Ten));
                return;
        }

        // Không đúng cú pháp → LUÔN chào + menu; đang dở phiếu thì nhắc việc đang chờ trước.
        if (state == ZaloStates.ChoXacNhanPhieu)
            await ReplyAsync(c, "📝 Bạn đang gửi dở một phiếu: nhắn 1 để xác nhận tích điểm, 0 để hủy, hoặc nhắn số điện thoại khác.\n" +
                                "(Nhắn 0 rồi nhắn \"menu\" nếu muốn làm việc khác.)");
        else if (state == ZaloStates.ChoSoDienThoai)
            await HelpAsync(c, "📝 Bạn đang gửi dở một phiếu: nhắn số điện thoại 10 chữ số (VD 0912345678) để tích điểm, hoặc 0 để hủy.");
        else
            await HelpAsync(c);
    }

    private async Task HelpAsync(Ctx c, string? nhacTruoc = null)
    {
        var help = ZaloText.Help(c.Oa.Ten, c.F.UserId != null, c.F.CustomerId != null, TenGoi(c.F.TenHienThi));
        await ReplyAsync(c, nhacTruoc == null ? help : nhacTruoc + "\n\n" + help);
    }

    /// <summary>Tên gọi trong câu chào: tên Zalo chia sẻ (cắt gọn), không có thì "bạn".</summary>
    private static string? TenGoi(string? ten) =>
        string.IsNullOrWhiteSpace(ten) ? null : ten.Trim().Length <= 30 ? ten.Trim() : null;

    // ---------------------------------------------------------------- ảnh phiếu

    private async Task ImageAsync(Ctx c, string url)
    {
        var bytes = await _sender.Api.DownloadAsync(url, ImageKinds.MaxBytes, c.Ct);
        var kind = bytes == null ? null : ImageKinds.Detect(bytes);
        if (bytes == null || kind == null)
        {
            await ReplyAsync(c, "Không tải được ảnh. Vui lòng gửi lại ảnh chụp màn hình (JPG/PNG, dưới 8 MB).");
            return;
        }
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (await c.Db.PointClaims.AnyAsync(x => x.AnhSha256 == sha, c.Ct))
        {
            await ReplyAsync(c, "Ảnh này đã được gửi tích điểm trước đó.");
            return;
        }

        await ReplyAsync(c, "⏳ Đã nhận ảnh, đang đọc thông tin phiên sạc...");
        AiReadResult ai;
        try
        {
            ai = await _reader.ReadAsync(bytes, kind.Value.Mime, c.Ct);
        }
        catch (Exception ex) when (!c.Ct.IsCancellationRequested)
        {
            _log.LogError(ex, "Lỗi đọc ảnh phiếu Zalo");
            ai = new AiReadResult { Success = false };
        }
        if (!ai.Success)
        {
            await ReplyAsync(c, "Chưa đọc được ảnh tự động. Bạn vui lòng gửi phiếu trên trang web (có thể tự nhập thông tin): " + _options.Url("/TichDiem"));
            return;
        }
        var r = ai.Data!;
        if (r.LaPhieuSac == false)
        {
            await ReplyAsync(c, "Ảnh không phải màn hình chi tiết phiên sạc. Mở ứng dụng VinFast → Lịch sử sạc → chọn phiên → chụp màn hình chi tiết rồi gửi lại.");
            return;
        }
        var ma = SessionIdDecoder.Normalize(r.MaPhien);
        if (ma == null)
        {
            await ReplyAsync(c, "Không đọc được mã dịch vụ (24 ký tự) trên ảnh. Vui lòng chụp rõ toàn bộ màn hình chi tiết phiên sạc, hoặc gửi trên web: " + _options.Url("/TichDiem"));
            return;
        }
        if (await _claims.IsClaimedAsync(ma))
        {
            await ReplyAsync(c, $"Phiên sạc …{ma[^6..]} đã được tích điểm trước đó.");
            return;
        }

        _storage.CleanupTemp();
        Directory.CreateDirectory(_storage.TempDir);
        var temp = Path.Combine(_storage.TempDir, $"{Guid.NewGuid():N}{kind.Value.Ext}");
        await File.WriteAllBytesAsync(temp, bytes, c.Ct);
        DiscardDraft(c.F); // ảnh mới thay ảnh cũ đang chờ
        var draft = new ZaloClaimDraft
        {
            TempFile = Path.GetFileName(temp), Sha256 = sha, AiJson = ai.Json, AiProvider = ai.Provider, AiModel = ai.Model, Receipt = r,
        };

        // Đã liên kết (đã xác minh) → ghi phiếu luôn.
        if (c.F.CustomerId is int cid)
        {
            var phone = await c.Db.Customers.Where(x => x.Id == cid).Select(x => x.SoDienThoai).FirstOrDefaultAsync(c.Ct);
            if (phone != null)
            {
                draft.Phone = phone;
                await SubmitAsync(c, draft);
                return;
            }
        }

        var summary = ZaloText.ReceiptSummary(r);
        if (c.F.SoDienThoaiTam is { } tam)
        {
            draft.Phone = tam;
            SetState(c.F, ZaloStates.ChoXacNhanPhieu, draft);
            await c.Db.SaveChangesAsync(c.Ct);
            var existing = await _claims.FindCustomerAsync(tam);
            await ReplyAsync(c, summary + "\n\n" + ZaloText.ConfirmPhone(tam, existing == null, existing?.HoTen == null ? null : Masking.Name(existing.HoTen)));
            return;
        }

        SetState(c.F, ZaloStates.ChoSoDienThoai, draft);
        await c.Db.SaveChangesAsync(c.Ct);
        await ReplyAsync(c, summary + "\n\n📱 Nhắn SỐ ĐIỆN THOẠI để tích điểm (VD 0912345678), hoặc bấm \"Chia sẻ\" ở tin tiếp theo.");
        await _sender.AskPhoneAsync(c.Db, c.Oa, c.F, c.Ct);
    }

    private async Task PhoneForDraftAsync(Ctx c, string phone)
    {
        var draft = LoadDraft(c.F);
        if (draft == null)
        {
            await DraftExpiredAsync(c);
            return;
        }
        draft.Phone = phone;
        SetState(c.F, ZaloStates.ChoXacNhanPhieu, draft);
        await c.Db.SaveChangesAsync(c.Ct);
        var existing = await _claims.FindCustomerAsync(phone);
        await ReplyAsync(c, ZaloText.ConfirmPhone(phone, existing == null, existing?.HoTen == null ? null : Masking.Name(existing.HoTen)));
    }

    private async Task ConfirmDraftAsync(Ctx c)
    {
        var draft = LoadDraft(c.F);
        if (draft?.Phone == null)
        {
            await DraftExpiredAsync(c);
            return;
        }
        c.F.SoDienThoaiTam = draft.Phone; // lần sau chỉ cần xác nhận 1/0
        await SubmitAsync(c, draft);
    }

    /// <summary>Zalo gửi SĐT đã xác minh của tài khoản (người dùng bấm "Chia sẻ") → liên kết; có phiếu đang chờ thì ghi luôn.</summary>
    private async Task SharedPhoneAsync(Ctx c, string? rawPhone, string? name)
    {
        var phone = TextNormalizer.Phone(rawPhone);
        if (phone == null)
        {
            await ReplyAsync(c, "Không nhận được số điện thoại hợp lệ từ Zalo. Bạn có thể nhắn trực tiếp số điện thoại để tích điểm.");
            return;
        }
        var customer = await c.Db.Customers.FirstOrDefaultAsync(x => x.SoDienThoai == phone, c.Ct);
        if (customer == null)
        {
            customer = new Customer { SoDienThoai = phone, HoTen = string.IsNullOrWhiteSpace(name) ? null : Cut(name.Trim(), 150) };
            c.Db.Customers.Add(customer);
            await c.Db.SaveChangesAsync(c.Ct);
        }
        else if (!customer.DangHoatDong)
        {
            await ReplyAsync(c, "Tài khoản của số này đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");
            return;
        }
        await ZaloLinkService.LinkCustomerAsync(c.Db, c.F, customer.Id, c.Ct);
        await c.Db.SaveChangesAsync(c.Ct);

        var draft = LoadDraft(c.F);
        await ReplyAsync(c, $"🔗 Đã liên kết Zalo với số {Masking.Phone(phone)}. Từ nay bạn chỉ cần gửi ảnh phiếu sạc; nhắn \"diem\" để xem điểm.");
        if (draft != null)
        {
            draft.Phone = phone;
            await SubmitAsync(c, draft);
        }
    }

    private async Task SubmitAsync(Ctx c, ZaloClaimDraft draft)
    {
        var temp = Path.Combine(_storage.TempDir, Path.GetFileName(draft.TempFile));
        DiscardDraft(c.F, deleteFile: false);
        await c.Db.SaveChangesAsync(c.Ct);
        if (!File.Exists(temp))
        {
            await DraftExpiredAsync(c);
            return;
        }
        var result = await _claims.SubmitAsync(new ClaimSubmission
        {
            Phone = draft.Phone!,
            HoTen = c.F.TenHienThi,
            Receipt = draft.Receipt,
            KhachSuaTay = false,
            TenantScope = ZaloOaResolver.TenantScope(c.Oa),
            TempImagePath = temp,
            ImageSha256 = draft.Sha256,
            AiJson = draft.AiJson,
            AiProvider = draft.AiProvider,
            AiModel = draft.AiModel,
        }, c.Ct);
        var text = ZaloText.ClaimResult(result.Decision, result.TenTram, result.TenChuDauTu, result.SoDuVi);
        if (result.Decision.BiTuChoi && c.Oa.TenantId != null
            && result.Decision.LyDoTuChoi.Any(x => x.Contains("trạm", StringComparison.OrdinalIgnoreCase)))
            text += $"\n(Kênh Zalo này chỉ nhận phiếu tại các trạm của {c.Oa.Ten}.)";
        await ReplyAsync(c, text);
    }

    private Task DraftExpiredAsync(Ctx c)
    {
        DiscardDraft(c.F);
        return ReplyAsync(c, "Phiếu đang gửi đã quá 30 phút. Vui lòng gửi lại ảnh phiếu sạc.");
    }

    // ---------------------------------------------------------------- tra cứu

    private async Task<Customer?> LinkedCustomerAsync(Ctx c)
    {
        if (c.F.CustomerId is not int id) return null;
        return await c.Db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, c.Ct);
    }

    private async Task NeedLinkAsync(Ctx c)
    {
        await ReplyAsync(c, ZaloText.NeedLink(c.Oa.Ten));
        await _sender.AskPhoneAsync(c.Db, c.Oa, c.F, c.Ct);
    }

    private async Task WalletsAsync(Ctx c)
    {
        var cus = await LinkedCustomerAsync(c);
        if (cus == null)
        {
            await NeedLinkAsync(c);
            return;
        }
        var wallets = (await _accounts.GetWalletsAsync(cus.Id))
            .Where(w => c.Oa.TenantId == null || w.TenantId == c.Oa.TenantId)
            .Select(w => new WalletLine(w.TenChuDauTu, w.SoDu, w.DiemCho)).ToList();
        await ReplyAsync(c, ZaloText.Wallets(wallets, _options.Url("/Khach")));
    }

    private async Task RewardsAsync(Ctx c)
    {
        var cus = await LinkedCustomerAsync(c);
        List<int> tenants;
        if (c.Oa.TenantId is int tid) tenants = new() { tid };
        else if (cus != null) tenants = (await _accounts.GetWalletsAsync(cus.Id)).Where(w => w.ChuDauTuHoatDong).Select(w => w.TenantId).Take(3).ToList();
        else
        {
            await NeedLinkAsync(c);
            return;
        }
        if (tenants.Count == 0)
        {
            await ReplyAsync(c, "Bạn chưa có điểm ở trạm nào. Gửi ảnh phiếu sạc để bắt đầu tích điểm nhé!");
            return;
        }
        var groups = new List<RewardGroup>();
        var ids = new List<int>();
        foreach (var t in tenants)
        {
            var name = await c.Db.Tenants.Where(x => x.Id == t).Select(x => x.Ten).FirstOrDefaultAsync(c.Ct) ?? "";
            var balance = cus == null ? 0 : await PointBook.BalanceAsync(c.Db, cus.Id, t, c.Ct);
            var rewards = await c.Db.Rewards.AsNoTracking()
                .Where(r => r.TenantId == t && r.DangMo && (r.SoLuongCon == null || r.SoLuongCon > 0))
                .OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem)
                .Take(Math.Max(0, ZaloText.MaxRewardChoices - ids.Count))
                .Select(r => new { r.Id, Line = new RewardLine(r.Ten, r.SoDiem, r.MoTa) }).ToListAsync(c.Ct);
            ids.AddRange(rewards.Select(r => r.Id));
            groups.Add(new RewardGroup(name, balance, rewards.Select(r => r.Line).ToList()));
        }

        if (cus == null)
        {
            // OA riêng, khách chưa liên kết: xem quà được, đổi phải liên kết số điện thoại qua Zalo trước.
            var list = string.Join("\n\n", groups.Select((g, i) =>
                ZaloText.Rewards(g.TenChuDauTu, 0, g.Rewards, _options.Url($"/Khach/Qua/{tenants[i]}"))));
            await ReplyAsync(c, list + "\n\n🔗 Để đổi quà ngay trên Zalo, bấm \"Chia sẻ\" số điện thoại ở tin bên dưới.");
            await _sender.AskPhoneAsync(c.Db, c.Oa, c.F, c.Ct);
            return;
        }
        if (!cus.DangHoatDong)
        {
            await ReplyAsync(c, "Tài khoản đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");
            return;
        }
        var duDiem = groups.Any(g => g.Rewards.Any(r => r.SoDiem <= g.SoDu));
        if (duDiem && !ZaloStates.IsClaim(ActiveState(c.F)))
        {
            SetPick(c.F, ZaloStates.ChonQua, new ZaloRewardPick { RewardIds = ids });
            await c.Db.SaveChangesAsync(c.Ct);
        }
        await ReplyAsync(c, ZaloText.RewardChoices(groups, _options.Url("/Khach")));
    }

    /// <summary>Bước đổi quà: trả true nếu tin thuộc bước này (chọn số / xác nhận / hủy).</summary>
    private async Task<bool> RewardStepAsync(Ctx c, string state, ZaloCommand cmd, string? text)
    {
        if (cmd.Kind == ZaloCommandKind.Huy)
        {
            ClearState(c.F);
            await c.Db.SaveChangesAsync(c.Ct);
            await ReplyAsync(c, "Đã thôi đổi quà. Nhắn 2 khi muốn xem lại quà, hoặc nhắn \"menu\" để xem các lựa chọn.");
            return true;
        }
        if (state == ZaloStates.XacNhanDoiQua && cmd.Kind == ZaloCommandKind.XacNhan)
        {
            await RedeemPickedAsync(c);
            return true;
        }
        if (state == ZaloStates.ChonQua && ZaloCommandParser.Number(text) is int so)
        {
            await PickRewardAsync(c, so);
            return true;
        }
        return false;
    }

    private async Task PickRewardAsync(Ctx c, int so)
    {
        var pick = LoadPick(c.F);
        var cus = await LinkedCustomerAsync(c);
        if (pick == null || cus == null)
        {
            ClearState(c.F);
            await c.Db.SaveChangesAsync(c.Ct);
            await HelpAsync(c);
            return;
        }
        if (so < 1 || so > pick.RewardIds.Count)
        {
            await ReplyAsync(c, $"Không có quà số {so}. Nhắn số từ 1 đến {pick.RewardIds.Count}, hoặc nhắn 0 để thôi.");
            return;
        }
        var reward = await c.Db.Rewards.AsNoTracking().FirstOrDefaultAsync(r => r.Id == pick.RewardIds[so - 1], c.Ct);
        if (reward is not { DangMo: true } || reward.SoLuongCon is <= 0)
        {
            await ReplyAsync(c, "Quà này vừa hết hoặc ngừng đổi. Vui lòng chọn số khác, hoặc nhắn 0 để thôi.");
            return;
        }
        var balance = await PointBook.BalanceAsync(c.Db, cus.Id, reward.TenantId, c.Ct);
        if (balance < reward.SoDiem)
        {
            await ReplyAsync(c, $"Bạn có {balance:N0} điểm, cần {reward.SoDiem:N0} điểm để đổi \"{reward.Ten}\". Chọn món có ✅, hoặc nhắn 0 để thôi.");
            return;
        }
        var tenChu = await c.Db.Tenants.Where(t => t.Id == reward.TenantId).Select(t => t.Ten).FirstOrDefaultAsync(c.Ct) ?? "";
        pick.RewardId = reward.Id;
        SetPick(c.F, ZaloStates.XacNhanDoiQua, pick);
        await c.Db.SaveChangesAsync(c.Ct);
        await ReplyAsync(c, ZaloText.ConfirmRedeem(reward.Ten, reward.SoDiem, balance, tenChu, reward.SoNgayHieuLuc));
    }

    private async Task RedeemPickedAsync(Ctx c)
    {
        var rewardId = LoadPick(c.F)?.RewardId;
        ClearState(c.F); // xóa trước: nhắn "1" lần nữa không đổi thêm món thứ hai
        await c.Db.SaveChangesAsync(c.Ct);
        var cus = await LinkedCustomerAsync(c);
        if (cus == null)
        {
            await NeedLinkAsync(c);
            return;
        }
        if (rewardId is not int rid)
        {
            await ReplyAsync(c, "Phiên đổi quà đã hết hạn. Nhắn 2 để chọn lại quà.");
            return;
        }
        var result = await _redemptions.RedeemAsync(cus.Id, rid, c.Ct, quaZaloDaXacMinh: true);
        if (!result.Ok)
        {
            await ReplyAsync(c, $"{result.Error} Nhắn 2 để chọn quà khác.");
            return;
        }
        var red = result.Value!;
        var tenChu = await c.Db.Tenants.Where(t => t.Id == red.TenantId).Select(t => t.Ten).FirstOrDefaultAsync(c.Ct) ?? "";
        var conLai = await PointBook.BalanceAsync(c.Db, cus.Id, red.TenantId, c.Ct);
        await ReplyAsync(c, ZaloText.Redeemed(red.MaKhuyenMai, red.TenQua, red.HetHan, tenChu, conLai));
        var display = RedemptionCode.Display(red.MaKhuyenMai);
        await _sender.ReplyImageAsync(c.Db, c.Oa, c.F, QrPng(display), $"{display} — {red.TenQua}", c.Ct);
    }

    private async Task CodesAsync(Ctx c)
    {
        var cus = await LinkedCustomerAsync(c);
        if (cus == null)
        {
            await NeedLinkAsync(c);
            return;
        }
        await RedemptionService.ExpireOverdueAsync(c.Db, cus.Id, c.Ct);
        var codes = await c.Db.Redemptions.AsNoTracking()
            .Where(r => r.CustomerId == cus.Id && r.TrangThai == RedemptionStatus.ChuaDung && (c.Oa.TenantId == null || r.TenantId == c.Oa.TenantId))
            .OrderBy(r => r.HetHan).Take(10).ToListAsync(c.Ct);
        var tids = codes.Select(r => r.TenantId).Distinct().ToList();
        var names = await c.Db.Tenants.Where(t => tids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Ten, c.Ct);
        await ReplyAsync(c, ZaloText.Codes(codes.Select(r => new CodeLine(r.MaKhuyenMai, r.TenQua, r.HetHan, names.GetValueOrDefault(r.TenantId, ""))).ToList(),
            _options.Url("/Khach/Ma")));
        foreach (var r in codes.Take(3))
        {
            var display = RedemptionCode.Display(r.MaKhuyenMai);
            await _sender.ReplyImageAsync(c.Db, c.Oa, c.F, QrPng(display), $"{display} — {r.TenQua}", c.Ct);
        }
    }

    private async Task OtpAsync(Ctx c)
    {
        var cus = await LinkedCustomerAsync(c);
        if (cus == null)
        {
            await NeedLinkAsync(c);
            return;
        }
        if (!cus.DangHoatDong)
        {
            await ReplyAsync(c, "Tài khoản đang bị khóa. Vui lòng liên hệ nhân viên tại trạm.");
            return;
        }
        var issued = await OtpService.IssueAsync(c.Db, cus.Id, c.Ct);
        if (!issued.Ok)
        {
            await ReplyAsync(c, issued.Error!);
            return;
        }
        await c.Db.SaveChangesAsync(c.Ct);
        await _sender.ReplyAsync(c.Db, c.Oa, c.F, ZaloText.Otp(issued.Value!, _options.Url("/Khach/DangNhapOtp")), "otp", c.Ct, ZaloText.OtpLog);
    }

    private async Task LinkCodeAsync(Ctx c, string? code)
    {
        var now = DateTime.Now;
        var wrong = await c.Db.ZaloOutbounds.CountAsync(o => o.ZaloOaId == c.Oa.Id && o.ZaloUserId == c.F.ZaloUserId
                                                             && o.Loai == "lk-sai" && o.TaoLuc > now.AddHours(-1), c.Ct);
        if (wrong >= MaxWrongLinkPerHour)
        {
            await ReplyAsync(c, "Bạn nhập sai mã liên kết quá nhiều lần. Vui lòng thử lại sau 1 giờ.");
            return;
        }
        var link = code == null ? null : await c.Db.ZaloLinkCodes.FirstOrDefaultAsync(x => x.Ma == code && x.DungLuc == null && x.HetHan > now, c.Ct);
        if (link == null)
        {
            await _sender.ReplyAsync(c.Db, c.Oa, c.F,
                "Mã liên kết không đúng hoặc đã hết hạn (mã gồm 6 ký tự, hiệu lực 15 phút). Vui lòng tạo mã mới trên trang web.", "lk-sai", c.Ct);
            return;
        }
        link.DungLuc = now;
        if (link.CustomerId is int cid)
        {
            await ZaloLinkService.LinkCustomerAsync(c.Db, c.F, cid, c.Ct);
            await c.Db.SaveChangesAsync(c.Ct);
            var phone = await c.Db.Customers.Where(x => x.Id == cid).Select(x => x.SoDienThoai).FirstAsync(c.Ct);
            await ReplyAsync(c, $"🔗 Đã liên kết Zalo với tài khoản {Masking.Phone(phone)}. Gửi ảnh phiếu sạc để tích điểm, nhắn \"diem\" để xem điểm.");
        }
        else if (link.UserId != null)
        {
            var user = await c.Db.Users.Where(u => u.Id == link.UserId).Select(u => new { u.HoTen, u.TenantId }).FirstOrDefaultAsync(c.Ct);
            if (user == null || (c.Oa.TenantId != null && user.TenantId != c.Oa.TenantId))
            {
                await c.Db.SaveChangesAsync(c.Ct);
                await ReplyAsync(c, "Tài khoản quản trị này không thuộc chủ đầu tư của OA. Vui lòng liên kết qua đúng Zalo OA của đơn vị mình.");
                return;
            }
            await ZaloLinkService.LinkUserAsync(c.Db, c.F, link.UserId, c.Ct);
            await c.Db.SaveChangesAsync(c.Ct);
            await ReplyAsync(c, $"🔗 Đã liên kết Zalo với tài khoản quản trị {user.HoTen}. Bạn sẽ nhận báo cáo và nhắc việc tại đây; nhắn \"bc\" để xem báo cáo trong ngày.");
        }
    }

    private async Task ReportAsync(Ctx c)
    {
        var user = await c.Db.Users.Where(u => u.Id == c.F.UserId && u.DangHoatDong).Select(u => new { u.Id, u.TenantId }).FirstOrDefaultAsync(c.Ct);
        if (user?.TenantId is not int tid)
        {
            await HelpAsync(c);
            return;
        }
        var owners = await ZaloReports.OwnerUserIdsAsync(c.Db, tid, c.Ct);
        if (!owners.Contains(user.Id))
        {
            await ReplyAsync(c, "Báo cáo ngày chỉ dành cho tài khoản chủ đầu tư.");
            return;
        }
        var report = await ZaloReports.BuildAsync(c.Db, tid, DateTime.Today, c.Ct);
        await ReplyAsync(c, ZaloText.Report(report));
    }

    // ---------------------------------------------------------------- tiện ích

    private Task ReplyAsync(Ctx c, string text) => _sender.ReplyAsync(c.Db, c.Oa, c.F, text, ZaloKinds.TraLoi, c.Ct);

    private static string? ActiveState(ZaloFollower f) =>
        f.TrangThai != null && f.TrangThaiHetHan > DateTime.Now ? f.TrangThai : null;

    private static void SetState(ZaloFollower f, string state, ZaloClaimDraft draft)
    {
        f.TrangThai = state;
        f.DuLieuTam = JsonSerializer.Serialize(draft);
        f.TrangThaiHetHan = DateTime.Now.Add(DraftLifetime);
    }

    private static ZaloClaimDraft? LoadDraft(ZaloFollower f)
    {
        if (!ZaloStates.IsClaim(ActiveState(f)) || string.IsNullOrEmpty(f.DuLieuTam)) return null;
        try { return JsonSerializer.Deserialize<ZaloClaimDraft>(f.DuLieuTam); }
        catch (JsonException) { return null; }
    }

    private void DiscardDraft(ZaloFollower f, bool deleteFile = true)
    {
        if (deleteFile && ZaloStates.IsClaim(f.TrangThai) && !string.IsNullOrEmpty(f.DuLieuTam))
        {
            try
            {
                var d = JsonSerializer.Deserialize<ZaloClaimDraft>(f.DuLieuTam);
                if (d != null)
                {
                    var p = Path.Combine(_storage.TempDir, Path.GetFileName(d.TempFile));
                    if (File.Exists(p)) File.Delete(p);
                }
            }
            catch { /* bỏ qua */ }
        }
        ClearState(f);
    }

    private static void ClearState(ZaloFollower f)
    {
        f.TrangThai = null;
        f.DuLieuTam = null;
        f.TrangThaiHetHan = null;
    }

    private static void SetPick(ZaloFollower f, string state, ZaloRewardPick pick)
    {
        f.TrangThai = state;
        f.DuLieuTam = JsonSerializer.Serialize(pick);
        f.TrangThaiHetHan = DateTime.Now.Add(RewardPickLifetime);
    }

    private static ZaloRewardPick? LoadPick(ZaloFollower f)
    {
        if (!ZaloStates.IsReward(ActiveState(f)) || string.IsNullOrEmpty(f.DuLieuTam)) return null;
        try { return JsonSerializer.Deserialize<ZaloRewardPick>(f.DuLieuTam); }
        catch (JsonException) { return null; }
    }

    private static byte[] QrPng(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(10);
    }

    private static string Cut(string s, int n) => s.Length > n ? s[..n] : s;
}
