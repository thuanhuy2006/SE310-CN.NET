namespace BookHaven.Web.Services.Integration;

// Hợp đồng giữa các module (xem bảng "Điểm giao tiếp" trong file phân công).
// Người cung cấp chốt chữ ký; các lớp Fake* bên dưới chỉ để module đơn hàng chạy trước khi phần kia merge.
// Khi người sở hữu merge bản thật: xóa lớp Fake tương ứng và đổi đăng ký DI trong OrderingServiceCollectionExtensions.

/// <summary>Hiệp — thông báo web + email xác nhận đơn (BUY-13).</summary>
public interface INotificationService
{
    Task OrderPlacedAsync(int orderGroupId, CancellationToken ct = default);
    Task OrderStatusChangedAsync(int orderId, CancellationToken ct = default);
}

/// <summary>Thuận — vận chuyển giả lập: phí ship cố định, mã vận đơn.</summary>
public interface IShippingService
{
    /// <summary>Phí ship cho một đơn con. Đơn chỉ có ebook trả về 0.</summary>
    long QuoteFee(string sellerId, bool hasPhysicalItems);
}

/// <summary>Thắng — cấp/thu hồi quyền đọc ebook.</summary>
public interface IEbookLicenseService
{
    /// <summary>Cấp quyền cho mọi dòng ebook của đơn con đã thanh toán. Phải idempotent.</summary>
    Task GrantForOrderAsync(int orderId, CancellationToken ct = default);
    Task RevokeForOrderAsync(int orderId, CancellationToken ct = default);
}

public class FakeNotificationService(ILogger<FakeNotificationService> logger) : INotificationService
{
    public Task OrderPlacedAsync(int orderGroupId, CancellationToken ct = default)
    {
        logger.LogInformation("[Fake] Thông báo đặt hàng thành công cho đơn tổng {GroupId}", orderGroupId);
        return Task.CompletedTask;
    }

    public Task OrderStatusChangedAsync(int orderId, CancellationToken ct = default)
    {
        logger.LogInformation("[Fake] Thông báo đổi trạng thái đơn {OrderId}", orderId);
        return Task.CompletedTask;
    }
}

public class FakeShippingService : IShippingService
{
    public const long FlatFee = 30_000;
    public long QuoteFee(string sellerId, bool hasPhysicalItems) => hasPhysicalItems ? FlatFee : 0;
}

public class FakeEbookLicenseService(ILogger<FakeEbookLicenseService> logger) : IEbookLicenseService
{
    public Task GrantForOrderAsync(int orderId, CancellationToken ct = default)
    {
        logger.LogInformation("[Fake] Cấp quyền ebook cho đơn {OrderId}", orderId);
        return Task.CompletedTask;
    }

    public Task RevokeForOrderAsync(int orderId, CancellationToken ct = default)
    {
        logger.LogInformation("[Fake] Thu hồi quyền ebook của đơn {OrderId}", orderId);
        return Task.CompletedTask;
    }
}
