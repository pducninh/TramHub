using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Pos;
using TramHub.Infrastructure.Shared;

namespace TramHub.Infrastructure.Data.Security;

/// <summary>
/// Khách tự xóa tài khoản (quyền xóa dữ liệu — Chính sách quyền riêng tư mục 9). Ẩn danh thay vì xóa dòng:
/// sổ cái điểm, phiếu, hóa đơn GIỮ NGUYÊN (không được sửa/xóa bút toán, chủ trạm cần số liệu, mã phiên phải tiếp tục bị chặn
/// tích lại) nhưng mọi thông tin nhận diện được xóa: SĐT (thay bằng "X{id}" — không phải số hợp lệ nên không ai đăng nhập được,
/// số thật đăng ký lại sẽ thành khách mới), tên, biển số, mật khẩu, xe, đánh giá, ảnh phiếu, liên kết Zalo, tin nhắn đã xử lý.
/// Điểm chưa dùng và mã quà chưa dùng bị hủy. Nơi ghép (Data) vì chạm dữ liệu Loyalty, POS, Zalo trên CSDL hệ thống.
/// </summary>
public static class CustomerErasure
{
    public static string AnonymousPhone(int customerId) => "X" + customerId;

    public static bool IsErased(string soDienThoai) => soDienThoai.StartsWith('X');

    /// <summary>
    /// Tiền khách nạp trước còn trong ví ở mọi chủ đầu tư. Còn tiền thì KHÔNG xóa tài khoản được: khách phải dùng hết hoặc nhận lại,
    /// vì sau khi ẩn danh không còn cách nào biết số tiền đó của ai.
    /// </summary>
    public static async Task<decimal> MoneyLeftAsync(AppDbContext db, int customerId, CancellationToken ct = default) =>
        await db.MoneyLedgers.Where(l => l.CustomerId == customerId).SumAsync(l => (decimal?)l.SoTien, ct) ?? 0;

    /// <summary>Ẩn danh khách trên CSDL hệ thống. Còn tiền trong ví thì ném lỗi (bên gọi kiểm <see cref="MoneyLeftAsync"/> trước). Trả đường dẫn ảnh phiếu cần xóa SAU khi lưu thành công. Gọi SaveChanges.</summary>
    public static async Task<List<string>> EraseAsync(AppDbContext db, StorageOptions storage, int customerId, DateTime now, CancellationToken ct = default)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId, ct);
        if (c == null || IsErased(c.SoDienThoai)) return [];
        if (await MoneyLeftAsync(db, customerId, ct) != 0) throw new InvalidOperationException("Khách còn tiền trong ví, chưa xóa được tài khoản.");

        c.SoDienThoai = AnonymousPhone(c.Id);
        c.HoTen = null;
        c.BienSo = null;
        c.MatKhauHash = null;
        c.KichHoatTokenHash = null;
        c.KichHoatHetHan = null;
        c.MaGioiThieu = null;
        c.DangHoatDong = false;
        c.BaoMatStamp = Guid.NewGuid().ToString("N"); // đăng xuất mọi phiên

        db.CustomerVehicles.RemoveRange(await db.CustomerVehicles.Where(v => v.CustomerId == c.Id).ToListAsync(ct));
        db.CustomerOtps.RemoveRange(await db.CustomerOtps.Where(o => o.CustomerId == c.Id).ToListAsync(ct));
        db.StationReviews.RemoveRange(await db.StationReviews.Where(r => r.CustomerId == c.Id).ToListAsync(ct));

        var files = new List<string>();
        foreach (var p in await db.PointClaims.Where(p => p.CustomerId == c.Id).ToListAsync(ct))
        {
            if (!string.IsNullOrEmpty(p.AnhPath))
            {
                try { files.Add(storage.Resolve(p.AnhPath)); } catch (InvalidOperationException) { /* đường dẫn lạ — bỏ qua */ }
            }
            p.AnhPath = string.Empty;
            p.BienSo = null;
        }

        foreach (var p in await db.DriverCharges.Where(p => p.CustomerId == c.Id).ToListAsync(ct))
        {
            if (!string.IsNullOrEmpty(p.AnhPath))
            {
                try { files.Add(storage.Resolve(p.AnhPath)); } catch (InvalidOperationException) { /* đường dẫn lạ — bỏ qua */ }
            }
            p.AnhPath = string.Empty;
            if (!DriverChargeRules.IsOpen(p.TrangThai)) continue;
            p.TrangThai = DriverChargeStatus.TuChoi;
            p.SessionId = null;
        }

        foreach (var r in await db.Redemptions.Where(r => r.CustomerId == c.Id && r.TrangThai == RedemptionStatus.ChuaDung).ToListAsync(ct))
            r.TrangThai = RedemptionStatus.Huy;

        // Đơn gọi món: SĐT + tên khách tự nhập khi gọi tại bàn (hóa đơn gộp mang tên cả bàn → xóa hết trên hóa đơn này).
        foreach (var o in await db.PosOrders.Include(o => o.Lines).Where(o => o.CustomerId == c.Id).ToListAsync(ct))
        {
            o.SoDienThoai = null;
            o.TenKhach = null;
            o.GhiChu = null;
            foreach (var l in o.Lines) (l.NguoiGoi, l.GhiChu) = (null, null);
        }
        // Thông tin người mua trên hóa đơn điện tử: đã (có thể đã) phát hành là chứng từ thuế nên giữ; chưa gửi thì xóa.
        foreach (var h in await db.PosEInvoices.Where(h => h.Order!.CustomerId == c.Id).ToListAsync(ct))
            if (PosEInvoiceRules.SuaDuoc(h)) (h.NguoiMua, h.TenDonVi, h.MaSoThue, h.DiaChi, h.Email) = (null, null, null, null, null);

        // Nhân viên có thể ghi biển số / tên khách vào ghi chú lượt rửa.
        foreach (var w in await db.CarWashSessions.Where(w => w.CustomerId == c.Id && w.GhiChu != null).ToListAsync(ct))
            w.GhiChu = null;

        // Lý do trả lại tiền do nhân viên gõ có thể chứa tên khách.
        foreach (var l in await db.MoneyLedgers.Where(l => l.CustomerId == c.Id && l.GhiChu != null).ToListAsync(ct))
            l.GhiChu = null;

        // Nội dung chuyển khoản rửa xe có thể chứa tên người chuyển — xóa chữ, giữ số tiền để đối soát.
        foreach (var t in await db.CarWashPayments.Where(t => t.Session != null && t.Session.CustomerId == c.Id).ToListAsync(ct))
            t.NoiDung = null;

        var followers = await db.ZaloFollowers.Where(f => f.CustomerId == c.Id).ToListAsync(ct);
        foreach (var f in followers)
        {
            f.CustomerId = null;
            f.LienKetLuc = null;
            f.SoDienThoaiTam = null;
            f.TrangThai = null;
            f.DuLieuTam = null;
            f.TrangThaiHetHan = null;
            // Tin nhắn khách đã gửi OA (ảnh phiếu, SĐT…) — chỉ xóa tin đã xử lý, và chỉ khi Zalo này không phải tài khoản quản trị.
            if (f.UserId == null && f.ZaloUserId != null)
                db.ZaloInbounds.RemoveRange(await db.ZaloInbounds
                    .Where(i => i.ZaloOaId == f.ZaloOaId && i.ZaloUserId == f.ZaloUserId && i.XuLyLuc != null).ToListAsync(ct));
        }
        db.ZaloOutbounds.RemoveRange(await db.ZaloOutbounds.Where(o => o.CustomerId == c.Id).ToListAsync(ct));

        await db.SaveChangesAsync(ct);
        return files;
    }

    /// <summary>Xóa ảnh phiếu trên đĩa (sau khi CSDL đã lưu). Lỗi từng tệp bỏ qua.</summary>
    public static void DeleteFiles(IEnumerable<string> files)
    {
        foreach (var f in files)
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { /* bỏ qua */ }
        }
    }
}
