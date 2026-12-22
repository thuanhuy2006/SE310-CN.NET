using BookHaven.Web.Services.Ordering;

namespace BookHaven.UnitTests;

/// <summary>Công thức phí: requirement v1.1 mục 4, BR-09.</summary>
public class FeeCalculatorTests
{
    [Theory]
    [InlineData(0, 5, 0)]
    [InlineData(100_000, 0, 0)]
    [InlineData(100_000, 5, 5_000)]
    [InlineData(300_000, 8, 24_000)]
    [InlineData(330_000, 1, 3_300)]
    [InlineData(89_000, 6.5, 5_785)]
    [InlineData(100_000, 100, 100_000)]
    public void Percent_tinh_dung_phan_tram(long amount, decimal percent, long expected) =>
        Assert.Equal(expected, FeeCalculator.Percent(amount, percent));

    [Theory]
    [InlineData(50, 1, 1)]    // 0,50 đồng → làm tròn lên 1
    [InlineData(49, 1, 0)]    // 0,49 đồng → 0
    [InlineData(250, 1, 3)]   // 2,50 đồng → 3 (không làm tròn kiểu ngân hàng về 2)
    [InlineData(105, 2.5, 3)] // 2,625 đồng → 3
    public void Percent_lam_tron_toi_dong_nua_dong_lam_tron_len(long amount, decimal percent, long expected) =>
        Assert.Equal(expected, FeeCalculator.Percent(amount, percent));

    [Fact]
    public void Percent_khong_mat_chinh_xac_voi_so_tien_lon() =>
        Assert.Equal(500_000_000_000L, FeeCalculator.Percent(10_000_000_000_000L, 5m));

    [Fact]
    public void SellerIncome_bang_gia_tri_hang_tru_hoa_hong_tru_phi_thanh_toan() =>
        Assert.Equal(272_700, FeeCalculator.SellerIncome(300_000, 24_000, 3_300));
}

/// <summary>Chọn % hoa hồng theo thể loại: riêng → của thể loại cha → mặc định (ADM-06).</summary>
public class FeeScheduleTests
{
    private const int VanHoc = 1, TieuThuyet = 2, KhoaHoc = 3, VatLy = 4;

    private static readonly FeeSchedule Schedule = new(versionId: 7, defaultCommission: 5m, paymentFee: 2m,
        categoryRates: new Dictionary<int, decimal> { [VanHoc] = 8m, [VatLy] = 0m, [KhoaHoc] = 6m },
        parents: new Dictionary<int, int?> { [VanHoc] = null, [TieuThuyet] = VanHoc, [KhoaHoc] = null, [VatLy] = KhoaHoc });

    [Fact]
    public void The_loai_co_muc_rieng_thi_dung_muc_rieng() => Assert.Equal(8m, Schedule.CommissionPercentFor(VanHoc));

    [Fact]
    public void The_loai_con_chua_cau_hinh_thi_theo_the_loai_cha() => Assert.Equal(8m, Schedule.CommissionPercentFor(TieuThuyet));

    [Fact]
    public void Muc_rieng_bang_0_van_la_muc_rieng() => Assert.Equal(0m, Schedule.CommissionPercentFor(VatLy));

    [Fact]
    public void The_loai_khong_co_trong_bieu_phi_thi_dung_mac_dinh() => Assert.Equal(5m, Schedule.CommissionPercentFor(999));
}
