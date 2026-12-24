using TramHub.Core.CarWash;
using Xunit;

namespace TramHub.Tests;

public class CarWashTimeTests
{
    private static CarWashPackage Goi(int? xit, int? bot, int? hut, bool theoMay = true) => new()
    {
        TheoTungMay = theoMay,
        GiayXitNuoc = xit,
        GiayBotTuyet = bot,
        GiayHutBui = hut,
    };

    private const CarWashMachines Ca3 = CarWashMachines.MayRua | CarWashMachines.BotTuyet | CarWashMachines.HutBui;

    [Fact]
    public void Tong_thoi_gian_bang_tong_cac_may_cong_thoi_gian_doi_may()
    {
        var g = Goi(15 * 60, 2 * 60, 8 * 60);
        Assert.Equal(25 * 60 + CarWashTimeRules.ThoiGianChuyenMayGiay, CarWashTimeRules.Tong(g, Ca3));
        Assert.Equal(15 * 60, CarWashTimeRules.Tong(g, CarWashMachines.MayRua)); // 1 máy: không cộng đổi máy
        Assert.Null(CarWashTimeRules.Validate(g, Ca3));
    }

    [Fact]
    public void Cach_cu_khong_co_gioi_han_rieng()
    {
        var g = Goi(900, 120, 480, theoMay: false);
        Assert.Empty(CarWashTimeRules.Limits(g, Ca3));
        Assert.Null(CarWashTimeRules.Validate(g, Ca3));
        Assert.False(CarWashTimeRules.CanFirmwareMoi(g, Ca3));
    }

    [Fact]
    public void Bat_buoc_nhap_gio_cho_moi_may_da_chon_va_tong_toi_da_60_phut()
    {
        Assert.NotNull(CarWashTimeRules.Validate(Goi(900, null, 480), Ca3));
        Assert.Null(CarWashTimeRules.Validate(Goi(900, null, null), CarWashMachines.MayRua));
        Assert.NotNull(CarWashTimeRules.Validate(Goi(40 * 60, 10 * 60, 10 * 60), Ca3));
        // Máy không có trong gói thì bỏ qua thời gian của nó
        Assert.Single(CarWashTimeRules.Limits(Goi(900, 120, 480), CarWashMachines.MayRua | CarWashMachines.DenKhoang));
    }

    [Fact]
    public void Khoang_ban_cu_bi_tu_choi_khi_goi_chia_gio_nhieu_may()
    {
        var bay = new CarWashBay { ThietBi = Ca3, FirmwareVersion = "1.3.0" };
        var g = Goi(900, 120, 480);
        Assert.NotNull(CarWashMachineRules.KiemTra(bay, Ca3, g));
        Assert.Null(CarWashMachineRules.KiemTra(bay, Ca3, Goi(null, null, null, theoMay: false)));
        bay.FirmwareVersion = "1.4.0";
        Assert.Null(CarWashMachineRules.KiemTra(bay, Ca3, g));
    }
}

public class CarWashUsageTests
{
    [Fact]
    public void Doc_gio_da_dung_va_tinh_phut_con_lai_tung_may()
    {
        Assert.Null(CarWashUsageRules.Parse("1,2"));
        Assert.Null(CarWashUsageRules.Parse("a,1,2"));
        var s = new CarWashSession
        {
            ThietBi = CarWashMachines.MayRua | CarWashMachines.BotTuyet | CarWashMachines.DenKhoang,
            TheoTungMay = true, GiayXitNuoc = 900, GiayBotTuyet = 120,
        };
        CarWashUsageRules.Apply(s, CarWashUsageRules.Parse("300,150,0")!);
        CarWashUsageRules.Apply(s, CarWashUsageRules.Parse("100,0,0")!); // tin đến trễ không làm số lùi
        var r = CarWashUsageRules.Remaining(s, conLaiLuotGiay: 1000);
        Assert.Equal(2, r.Count);
        Assert.Equal(600, r.Single(x => x.May == CarWashMachines.MayRua).ConLaiGiay);
        Assert.Equal(0, r.Single(x => x.May == CarWashMachines.BotTuyet).ConLaiGiay);
        // Không vượt tổng thời gian còn lại của lượt
        Assert.Equal(200, CarWashUsageRules.Remaining(s, 200).Single(x => x.May == CarWashMachines.MayRua).ConLaiGiay);
        Assert.Empty(CarWashUsageRules.Remaining(new CarWashSession { ThietBi = CarWashMachines.MayRua }, 100));
    }
}
