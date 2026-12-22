using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance;

namespace BookHaven.UnitTests;

/// <summary>Thu nhập seller = Giá trị hàng − Phí hoa hồng − Phí thanh toán (requirement v1.1 mục 4).</summary>
public class SellerIncomeCalculatorTests
{
    [Fact]
    public void Tinh_tu_don_hang_dung_muc_phi_da_luu_trong_don()
    {
        var order = new Order { ItemsTotal = 300_000, ShippingFee = 30_000, Total = 330_000, CommissionAmount = 24_000, PaymentFeeAmount = 3_300 };

        Assert.Equal(new SellerIncomeBreakdown(300_000, 24_000, 3_300, 272_700), SellerIncomeCalculator.Calculate(order));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30_000)]
    [InlineData(500_000)]
    public void Phi_van_chuyen_khong_anh_huong_thu_nhap(long shippingFee)
    {
        var order = new Order { ItemsTotal = 100_000, ShippingFee = shippingFee, Total = 100_000 + shippingFee, CommissionAmount = 5_000, PaymentFeeAmount = 2_000 };

        Assert.Equal(93_000, SellerIncomeCalculator.Calculate(order).SellerIncome);
    }

    [Fact]
    public void Tinh_tu_phan_tram_voi_ebook_khong_co_phi_ship() =>
        Assert.Equal(new SellerIncomeBreakdown(45_000, 2_250, 900, 41_850), SellerIncomeCalculator.CalculateFromRates(45_000, 5m, 2m));

    [Fact]
    public void Don_gia_tri_0_thi_thu_nhap_0() => Assert.Equal(0, SellerIncomeCalculator.CalculateFromRates(0, 5m, 2m).SellerIncome);

    [Fact]
    public void Don_null_bi_tu_choi() => Assert.Throws<ArgumentNullException>(() => SellerIncomeCalculator.Calculate(null!));

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    public void So_tien_am_bi_tu_choi(long items, long commission, long paymentFee) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SellerIncomeCalculator.Calculate(items, commission, paymentFee));
}
