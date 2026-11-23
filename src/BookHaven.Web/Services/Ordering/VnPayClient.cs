using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Ordering;

/// <summary>Cấu hình VNPay sandbox. TmnCode/HashSecret đặt qua user-secrets hoặc biến môi trường, không commit.</summary>
public class VnPayOptions
{
    public const string Section = "VnPay";
    public string TmnCode { get; set; } = "";
    public string HashSecret { get; set; } = "";
    public string PaymentUrl { get; set; } = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
    public string Version { get; set; } = "2.1.0";
    /// <summary>Khi chưa có tài khoản sandbox: dùng trang giả lập nội bộ (chỉ Development).</summary>
    public bool UseSimulator { get; set; }
}

public record VnPayPaymentRequest(string TxnRef, long Amount, string OrderInfo, string ReturnUrl, string IpAddress, DateTime CreatedUtc);

/// <summary>
/// Tạo URL thanh toán và kiểm tra chữ ký HMAC-SHA512 theo tài liệu VNPay 2.1.0:
/// sắp xếp tham số vnp_* theo khóa, URL-encode, nối bằng &, ký bằng HashSecret.
/// </summary>
public class VnPayClient(IOptions<VnPayOptions> options, IOptions<OrderingOptions> ordering)
{
    public const string SimulatorPath = "/Buyer/Payment/Simulator";
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private VnPayOptions Options => options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Options.TmnCode) && !string.IsNullOrWhiteSpace(Options.HashSecret);
    public bool UsesSimulator => Options.UseSimulator;

    public string CreatePaymentUrl(VnPayPaymentRequest request)
    {
        if (!IsConfigured) throw new InvalidOperationException("Chưa cấu hình VnPay:TmnCode và VnPay:HashSecret.");
        var created = request.CreatedUtc + VietnamOffset;
        var data = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Version"] = Options.Version,
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = Options.TmnCode,
            ["vnp_Amount"] = (request.Amount * 100).ToString(),
            ["vnp_CurrCode"] = "VND",
            ["vnp_TxnRef"] = request.TxnRef,
            ["vnp_OrderInfo"] = request.OrderInfo,
            ["vnp_OrderType"] = "other",
            ["vnp_Locale"] = "vn",
            ["vnp_ReturnUrl"] = request.ReturnUrl,
            ["vnp_IpAddr"] = request.IpAddress,
            ["vnp_CreateDate"] = created.ToString("yyyyMMddHHmmss"),
            ["vnp_ExpireDate"] = (created + ordering.Value.PaymentTimeout).ToString("yyyyMMddHHmmss"),
        };
        var query = BuildQuery(data);
        var baseUrl = Options.UseSimulator ? SimulatorPath : Options.PaymentUrl;
        return $"{baseUrl}?{query}&vnp_SecureHash={Sign(query)}";
    }

    /// <summary>Kiểm tra chữ ký của dữ liệu VNPay gửi về (Return URL hoặc IPN).</summary>
    public bool VerifySignature(IEnumerable<KeyValuePair<string, string>> parameters)
    {
        if (!IsConfigured) return false;
        var all = parameters.ToList();
        var received = all.FirstOrDefault(x => x.Key == "vnp_SecureHash").Value;
        if (string.IsNullOrEmpty(received)) return false;
        var data = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in all)
            if (key.StartsWith("vnp_", StringComparison.Ordinal) && key is not "vnp_SecureHash" and not "vnp_SecureHashType" && !string.IsNullOrEmpty(value))
                data[key] = value;
        var expected = Sign(BuildQuery(data));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(received.ToLowerInvariant()));
    }

    /// <summary>Ký một bộ tham số (dùng cho trang giả lập và kiểm thử).</summary>
    public string SignParameters(IEnumerable<KeyValuePair<string, string>> parameters)
    {
        var data = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in parameters)
            if (key.StartsWith("vnp_", StringComparison.Ordinal) && key is not "vnp_SecureHash" and not "vnp_SecureHashType" && !string.IsNullOrEmpty(value))
                data[key] = value;
        return Sign(BuildQuery(data));
    }

    private static string BuildQuery(SortedDictionary<string, string> data) =>
        string.Join('&', data.Select(x => $"{WebUtility.UrlEncode(x.Key)}={WebUtility.UrlEncode(x.Value)}"));

    private string Sign(string data)
    {
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(Options.HashSecret));
        return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
    }
}
