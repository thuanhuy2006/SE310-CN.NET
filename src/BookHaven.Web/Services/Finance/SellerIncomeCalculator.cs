using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;

namespace BookHaven.Web.Services.Finance;

/// <summary>Phân rã thu nhập người bán cho một đơn con (BR-09, BR-10, mục 4).</summary>
public record SellerIncomeBreakdown(long ItemsTotal, long CommissionAmount, long PaymentFeeAmount, long SellerIncome);

/// <summary>
/// Công thức tính thu nhập người bán dùng chung cho toàn module tài chính:
/// Thu nhập = Giá trị hàng − Hoa hồng − Phí thanh toán (không tính phí ship, dùng snapshot phí trong Order).
/// </summary>
public static class SellerIncomeCalculator
{
    public static SellerIncomeBreakdown Calculate(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return Calculate(order.ItemsTotal, order.CommissionAmount, order.PaymentFeeAmount);
    }

    public static SellerIncomeBreakdown Calculate(long itemsTotal, long commissionAmount, long paymentFeeAmount)
    {
        if (itemsTotal < 0) throw new ArgumentOutOfRangeException(nameof(itemsTotal), "Giá trị hàng không được âm.");
        if (commissionAmount < 0) throw new ArgumentOutOfRangeException(nameof(commissionAmount), "Phí hoa hồng không được âm.");
        if (paymentFeeAmount < 0) throw new ArgumentOutOfRangeException(nameof(paymentFeeAmount), "Phí thanh toán không được âm.");
        var income = FeeCalculator.SellerIncome(itemsTotal, commissionAmount, paymentFeeAmount);
        return new SellerIncomeBreakdown(itemsTotal, commissionAmount, paymentFeeAmount, income);
    }

    public static SellerIncomeBreakdown CalculateFromRates(long itemsTotal, decimal commissionPercent, decimal paymentFeePercent)
    {
        if (itemsTotal < 0) throw new ArgumentOutOfRangeException(nameof(itemsTotal), "Giá trị hàng không được âm.");
        var commission = FeeCalculator.Percent(itemsTotal, commissionPercent);
        var paymentFee = FeeCalculator.Percent(itemsTotal, paymentFeePercent);
        return Calculate(itemsTotal, commission, paymentFee);
    }
}
