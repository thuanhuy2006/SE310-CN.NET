using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Integration;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Ordering;

/// <summary>Kết quả xử lý callback. RspCode/Message theo bảng mã IPN của VNPay.</summary>
public record VnPayCallbackResult(string RspCode, string Message, int? OrderGroupId = null, bool PaymentSucceeded = false)
{
    public static VnPayCallbackResult InvalidSignature => new("97", "Invalid signature");
    public static VnPayCallbackResult NotFound => new("01", "Order not found");
    public static VnPayCallbackResult InvalidAmount => new("04", "Invalid amount");
}

public class PaymentService(ApplicationDbContext db, VnPayClient vnPay, OrderService orders, IEbookLicenseService ebooks,
    INotificationService notifications, TimeProvider clock, ILogger<PaymentService> logger)
{
    public string CreatePaymentUrl(Payment payment, string orderGroupCode, string returnUrl, IPAddress? ipAddress) =>
        vnPay.CreatePaymentUrl(new VnPayPaymentRequest(
            payment.TxnRef, payment.Amount, $"Thanh toan don hang {orderGroupCode}", returnUrl,
            ClientIp(ipAddress), clock.GetUtcNow().UtcDateTime));

    /// <summary>VNPay cần IPv4: loopback IPv6 (::1) → 127.0.0.1, IPv4-mapped (::ffff:a.b.c.d) → a.b.c.d.</summary>
    public static string ClientIp(IPAddress? address) => address switch
    {
        null => "127.0.0.1",
        _ when IPAddress.IsLoopback(address) => "127.0.0.1",
        _ when address.IsIPv4MappedToIPv6 => address.MapToIPv4().ToString(),
        _ => address.ToString()
    };

    /// <summary>
    /// Xử lý kết quả VNPay từ IPN hoặc Return URL. Idempotent (NFR-09): giao dịch chỉ được
    /// "nhận" một lần bằng UPDATE có điều kiện Status = Pending; lần gọi sau trả mã 02.
    /// </summary>
    public async Task<VnPayCallbackResult> ProcessVnPayCallbackAsync(IEnumerable<KeyValuePair<string, string>> parameters, CancellationToken ct = default)
    {
        var data = parameters.ToDictionary(x => x.Key, x => x.Value);
        if (!vnPay.VerifySignature(data))
        {
            logger.LogWarning("VNPay callback with invalid signature for {TxnRef}", data.GetValueOrDefault("vnp_TxnRef"));
            return VnPayCallbackResult.InvalidSignature;
        }
        var txnRef = data.GetValueOrDefault("vnp_TxnRef") ?? "";
        var payment = await db.Payments.Include(x => x.Group).ThenInclude(x => x.Orders).ThenInclude(x => x.Items)
            .SingleOrDefaultAsync(x => x.TxnRef == txnRef, ct);
        if (payment is null) return VnPayCallbackResult.NotFound;
        if (!long.TryParse(data.GetValueOrDefault("vnp_Amount"), out var amount) || amount != payment.Amount * 100)
            return VnPayCallbackResult.InvalidAmount;
        if (payment.Status != PaymentStatus.Pending)
            return new("02", "Order already confirmed", payment.OrderGroupId, payment.Status == PaymentStatus.Succeeded);

        var success = data.GetValueOrDefault("vnp_ResponseCode") == "00" && data.GetValueOrDefault("vnp_TransactionStatus") == "00";
        var now = clock.GetUtcNow().UtcDateTime;
        var newStatus = success ? PaymentStatus.Succeeded : PaymentStatus.Failed;
        var responseCode = Truncate(data.GetValueOrDefault("vnp_ResponseCode"), 10);
        var transactionNo = Truncate(data.GetValueOrDefault("vnp_TransactionNo"), 40);
        var bankCode = Truncate(data.GetValueOrDefault("vnp_BankCode"), 20);
        // Mục 10: lưu dữ liệu phản hồi gốc của cổng (bỏ chữ ký) để tra cứu.
        var raw = JsonSerializer.Serialize(data.Where(x => x.Key != "vnp_SecureHash").OrderBy(x => x.Key, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.Value));
        var licenseOrders = new List<int>();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var claimed = await db.Payments.Where(x => x.Id == payment.Id && x.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, newStatus)
                .SetProperty(x => x.ResponseCode, responseCode)
                .SetProperty(x => x.TransactionNo, transactionNo)
                .SetProperty(x => x.BankCode, bankCode)
                .SetProperty(x => x.RawResponse, raw)
                .SetProperty(x => x.ProcessedAt, now), ct);
        if (claimed == 0)
            return new("02", "Order already confirmed", payment.OrderGroupId, false);
        // Đồng bộ entity đang được theo dõi với dòng vừa cập nhật để các thao tác sau trong cùng DbContext thấy đúng.
        payment.Status = newStatus;
        payment.ResponseCode = responseCode;
        payment.TransactionNo = transactionNo;
        payment.BankCode = bankCode;
        payment.RawResponse = raw;
        payment.ProcessedAt = now;

        var revokeOrders = new List<int>();
        var cancelledOrders = new List<int>();
        if (!success)
        {
            // BUY-08: thanh toán online thất bại → đơn chuyển "Đã hủy" và tồn kho được trả lại.
            foreach (var order in payment.Group.Orders.Where(x => x.Status == OrderStatus.AwaitingPayment))
            {
                if (await orders.ApplyAsync(order, OrderStatus.Cancelled, OrderActor.System, null, $"Thanh toán VNPay thất bại (mã {responseCode})", now, ct))
                    revokeOrders.Add(order.Id);
                cancelledOrders.Add(order.Id);
            }
        }
        else
        {
            payment.Group.PaidAt ??= now;
            foreach (var order in payment.Group.Orders)
            {
                if (order.Status == OrderStatus.AwaitingPayment)
                {
                    var to = order.IsEbookOnly ? OrderStatus.Delivered : OrderStatus.AwaitingConfirmation;
                    await orders.ApplyAsync(order, to, OrderActor.System, null, $"Thanh toán VNPay thành công (GD {transactionNo})", now, ct);
                    if (order.IsEbookOnly) licenseOrders.Add(order.Id); // BR-16: cấp quyền ngay
                }
                else if (order.Status == OrderStatus.Cancelled && order.RefundStatus == RefundStatus.None)
                {
                    // Người mua đã hủy / hết hạn nhưng tiền vẫn về: chờ hoàn tiền.
                    order.PaidAt = now;
                    order.RefundStatus = RefundStatus.Pending;
                    order.RefundAmount = order.Total;
                    order.Version++;
                }
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("VNPay {TxnRef} processed: {Status} ({Code})", txnRef, newStatus, responseCode);

        foreach (var orderId in licenseOrders)
            await SafeAsync(() => ebooks.GrantForOrderAsync(orderId, ct), "cấp quyền ebook");
        foreach (var orderId in revokeOrders)
            await SafeAsync(() => ebooks.RevokeForOrderAsync(orderId, ct), "thu hồi ebook");
        // BUY-13: thanh toán thất bại → đơn con chuyển "Đã hủy", báo người mua (và người bán) như khi job tự hủy đơn.
        foreach (var orderId in cancelledOrders)
            await SafeAsync(() => notifications.OrderStatusChangedAsync(orderId, ct), "gửi thông báo hủy đơn");
        if (success)
            await SafeAsync(() => notifications.OrderPlacedAsync(payment.OrderGroupId, ct), "gửi thông báo");
        return new("00", "Confirm Success", payment.OrderGroupId, success);
    }

    private static string? Truncate(string? value, int length) => value is null || value.Length <= length ? value : value[..length];

    private async Task SafeAsync(Func<Task> action, string what)
    {
        try { await action(); }
        catch (Exception ex) { logger.LogError(ex, "Không thể {What}", what); }
    }
}
