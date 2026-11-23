using System.Globalization;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;

namespace BookHaven.Web.Services.Ordering;

/// <summary>Định dạng hiển thị dùng chung cho view đơn hàng.</summary>
public static class OrderFormat
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static string Vnd(long amount) => amount.ToString("#,##0", Vietnamese) + " ₫";
    public static string Percent(decimal value) => value.ToString("0.##", Vietnamese) + "%";
    public static string Time(DateTime? utc) => utc is DateTime value ? (value + VietnamOffset).ToString("dd/MM/yyyy HH:mm") : "—";
    public static string Format(BookFormat format) => format == BookFormat.Ebook ? "Ebook" : "Sách giấy";
    public static string Method(PaymentMethod method) => method == PaymentMethod.VnPay ? "VNPay" : "Thanh toán khi nhận hàng (COD)";
    public static string Actor(OrderActor actor) => actor switch
    {
        OrderActor.Buyer => "Người mua",
        OrderActor.Seller => "Người bán",
        OrderActor.Admin => "Quản trị viên",
        _ => "Hệ thống"
    };
    public static string Payment(PaymentStatus status) => status switch
    {
        PaymentStatus.Succeeded => "Thành công",
        PaymentStatus.Failed => "Thất bại",
        _ => "Đang chờ"
    };
    public static string Refund(RefundStatus status) => status switch
    {
        RefundStatus.Pending => "Chờ hoàn tiền",
        RefundStatus.Done => "Đã hoàn tiền",
        _ => ""
    };
}
