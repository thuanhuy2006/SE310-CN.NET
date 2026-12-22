namespace BookHaven.Web.Services.Ordering;

/// <summary>
/// Các mốc thời gian của vòng đời đơn (requirement v1.1 mục 7: "giá trị gợi ý, cấu hình được").
/// Cấu hình ở section "Ordering" (định dạng TimeSpan, ví dụ "00:15:00"); khi demo có thể rút xuống vài phút.
/// Job nền của Thuận đọc các giá trị này qua IOptions&lt;OrderingOptions&gt;.
/// </summary>
public class OrderingOptions
{
    public const string Section = "Ordering";
    /// <summary>BR-03: đơn online chưa thanh toán sau thời gian này thì tự hủy (cũng là vnp_ExpireDate).</summary>
    public TimeSpan PaymentTimeout { get; set; } = TimeSpan.FromMinutes(15);
    /// <summary>BR-02: seller không xác nhận sau thời gian này thì tự hủy.</summary>
    public TimeSpan ConfirmationTimeout { get; set; } = TimeSpan.FromHours(48);
    /// <summary>BR-06, BR-08: hết thời gian này kể từ khi giao mà không có yêu cầu đổi trả thì chuyển Hoàn tất.</summary>
    public TimeSpan ReturnWindow { get; set; } = TimeSpan.FromDays(7);
    /// <summary>ADM-05: người bán không phản hồi yêu cầu đổi trả sau thời gian này thì Admin được phân xử, để đơn không bị treo.</summary>
    public TimeSpan ReturnResponseTimeout { get; set; } = TimeSpan.FromHours(48);
}
