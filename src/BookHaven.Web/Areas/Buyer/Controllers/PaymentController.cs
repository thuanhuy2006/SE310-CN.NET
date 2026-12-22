using System.Text.Json;
using BookHaven.Web.Data;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public record PaymentResultViewModel(bool Success, string Message, string? GroupCode, int? GroupId);
public record SimulatorViewModel(string TxnRef, long Amount, string OrderInfo, string ReturnUrl, IReadOnlyDictionary<string, string> Parameters);

/// <summary>Tích hợp VNPay sandbox: Return URL (trình duyệt quay về) và IPN (VNPay gọi máy chủ).</summary>
public class PaymentController(PaymentService payments, VnPayClient vnPay, ApplicationDbContext db, IWebHostEnvironment environment,
    ILogger<PaymentController> logger) : BuyerBaseController
{
    /// <summary>
    /// Return URL. Kiểm tra chữ ký và xử lý idempotent giống IPN (máy chạy localhost không nhận được IPN),
    /// nên giao dịch vẫn chỉ được ghi nhận một lần dù cả hai cùng đến.
    /// </summary>
    [HttpGet, AllowAnonymous]
    public async Task<IActionResult> VnPayReturn(CancellationToken ct)
    {
        var result = await payments.ProcessVnPayCallbackAsync(Query(), ct);
        var groupCode = result.OrderGroupId is int id
            ? await db.OrderGroups.Where(x => x.Id == id).Select(x => x.Code).SingleOrDefaultAsync(ct)
            : null;
        var message = result.RspCode switch
        {
            "97" => "Chữ ký không hợp lệ. Giao dịch không được ghi nhận.",
            "01" => "Không tìm thấy giao dịch.",
            "04" => "Số tiền thanh toán không khớp đơn hàng.",
            _ when result.PaidAfterCancel => "Đã nhận được tiền nhưng đơn đã hủy trước đó vì quá hạn thanh toán. Toàn bộ số tiền sẽ được hoàn lại cho bạn.",
            _ when result.PaymentSucceeded => "Thanh toán thành công. Đơn hàng đã được chuyển cho người bán.",
            _ => "Thanh toán không thành công nên đơn đã hủy và sách đã được trả về kho. Bạn có thể thêm sách vào giỏ và đặt lại."
        };
        return View(new PaymentResultViewModel(result.PaymentSucceeded && !result.PaidAfterCancel, message, groupCode, result.OrderGroupId));
    }

    /// <summary>IPN URL khai báo trên cổng merchant VNPay: GET /Buyer/Payment/VnPayIpn.</summary>
    [HttpGet, AllowAnonymous, IgnoreAntiforgeryToken]
    public async Task<IActionResult> VnPayIpn(CancellationToken ct)
    {
        try
        {
            var result = await payments.ProcessVnPayCallbackAsync(Query(), ct);
            return IpnResponse(result.RspCode, result.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "VNPay IPN failed");
            return IpnResponse("99", "Unknown error");
        }
    }

    /// <summary>Trang giả lập cổng VNPay (chỉ Development, khi chưa cấu hình tài khoản sandbox).</summary>
    [HttpGet, Authorize]
    public IActionResult Simulator()
    {
        if (!environment.IsDevelopment() || !vnPay.UsesSimulator) return NotFound();
        var data = Query().Where(x => x.Key != "vnp_SecureHash").ToDictionary(x => x.Key, x => x.Value);
        if (!vnPay.VerifySignature(Query())) return BadRequest("Chữ ký không hợp lệ.");
        long.TryParse(data.GetValueOrDefault("vnp_Amount"), out var amount);
        return View(new SimulatorViewModel(data.GetValueOrDefault("vnp_TxnRef") ?? "", amount / 100,
            data.GetValueOrDefault("vnp_OrderInfo") ?? "", data.GetValueOrDefault("vnp_ReturnUrl") ?? "", data));
    }

    [HttpPost, Authorize, ValidateAntiForgeryToken]
    public IActionResult Simulator(string outcome, [FromForm] Dictionary<string, string> p)
    {
        if (!environment.IsDevelopment() || !vnPay.UsesSimulator) return NotFound();
        var success = outcome == "success";
        var result = new Dictionary<string, string?>
        {
            ["vnp_TmnCode"] = p.GetValueOrDefault("vnp_TmnCode") ?? "",
            ["vnp_Amount"] = p.GetValueOrDefault("vnp_Amount") ?? "",
            ["vnp_BankCode"] = "NCB",
            ["vnp_OrderInfo"] = p.GetValueOrDefault("vnp_OrderInfo") ?? "",
            ["vnp_PayDate"] = DateTime.UtcNow.AddHours(7).ToString("yyyyMMddHHmmss"),
            ["vnp_ResponseCode"] = success ? "00" : "24",
            ["vnp_TransactionStatus"] = success ? "00" : "02",
            ["vnp_TransactionNo"] = success ? Random.Shared.Next(10_000_000, 99_999_999).ToString() : "0",
            ["vnp_TxnRef"] = p.GetValueOrDefault("vnp_TxnRef") ?? ""
        };
        result["vnp_SecureHash"] = vnPay.SignParameters(result.Select(x => new KeyValuePair<string, string>(x.Key, x.Value ?? "")));
        return Redirect(Url.Action(nameof(VnPayReturn))! + QueryString.Create(result).ToUriComponent());
    }

    // VNPay đọc đúng tên "RspCode"/"Message" nên không dùng camelCase mặc định của ASP.NET Core.
    private static readonly JsonSerializerOptions IpnJson = new();
    private static JsonResult IpnResponse(string code, string message) => new(new { RspCode = code, Message = message }, IpnJson);

    private IEnumerable<KeyValuePair<string, string>> Query() =>
        Request.Query.Select(x => new KeyValuePair<string, string>(x.Key, x.Value.ToString()));
}
