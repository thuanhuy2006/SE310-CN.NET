using System.Text;
using System.Text.Encodings.Web;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;

namespace BookHaven.Web.Services.Accounts;

/// <summary>Nội dung email (BUY-13). Mọi dữ liệu người dùng nhập đều được mã hóa HTML để chống chèn mã (NFR-06).</summary>
public static class EmailTemplates
{
    private static readonly HtmlEncoder Html = HtmlEncoder.Default;

    public static string AbsoluteUrl(string baseUrl, string? path) =>
        string.IsNullOrEmpty(path) ? baseUrl.TrimEnd('/') + "/" : baseUrl.TrimEnd('/') + path;

    /// <summary>Email chung: tiêu đề + nội dung + nút mở trang.</summary>
    public static (string Html, string Text) Simple(string recipientName, string title, string message, string? link)
    {
        var html = Layout(title, $"""
            <p>Xin chào {Html.Encode(recipientName)},</p>
            <p>{Html.Encode(message)}</p>
            {Button(link, "Xem chi tiết")}
            """);
        var text = $"Xin chào {recipientName},\n\n{title}\n{message}\n\n{link}\n\n— BookHaven";
        return (html, text);
    }

    /// <summary>Email xác nhận đặt hàng: mã đơn, danh sách sách theo từng shop, tổng tiền, địa chỉ nhận.</summary>
    public static (string Subject, string Html, string Text) OrderPlaced(OrderGroup group, string recipientName,
        IReadOnlyDictionary<string, string> shopNames, string link)
    {
        var subject = $"[BookHaven] Xác nhận đơn hàng {group.Code}";
        var rows = new StringBuilder();
        var text = new StringBuilder();
        foreach (var order in group.Orders.OrderBy(o => o.Id))
        {
            var shop = shopNames.GetValueOrDefault(order.SellerId, "Shop");
            rows.Append($"""<tr><td colspan="3" style="padding:8px 0 4px;font-weight:bold">{Html.Encode(shop)} · đơn {Html.Encode(order.Code)}</td></tr>""");
            text.AppendLine($"{shop} · đơn {order.Code}");
            foreach (var item in order.Items)
            {
                rows.Append($"""
                    <tr><td style="padding:2px 0">{Html.Encode(item.Title)} <span style="color:#666">({Html.Encode(item.SkuName)})</span></td>
                    <td style="text-align:center">x{item.Quantity}</td><td style="text-align:right">{OrderFormat.Vnd(item.LineTotal)}</td></tr>
                    """);
                text.AppendLine($"  - {item.Title} ({item.SkuName}) x{item.Quantity}: {OrderFormat.Vnd(item.LineTotal)}");
            }
            if (order.ShippingFee > 0)
            {
                rows.Append($"""<tr><td style="color:#666">Phí vận chuyển</td><td></td><td style="text-align:right">{OrderFormat.Vnd(order.ShippingFee)}</td></tr>""");
                text.AppendLine($"  Phí vận chuyển: {OrderFormat.Vnd(order.ShippingFee)}");
            }
        }

        var html = Layout("Cảm ơn bạn đã đặt hàng!", $"""
            <p>Xin chào {Html.Encode(recipientName)},</p>
            <p>BookHaven đã nhận đơn hàng <strong>{Html.Encode(group.Code)}</strong> lúc {OrderFormat.Time(group.CreatedAt)}.</p>
            <table style="width:100%;border-collapse:collapse;font-size:14px">{rows}
              <tr><td colspan="2" style="padding-top:8px;border-top:1px solid #ddd;font-weight:bold">Tổng thanh toán</td>
                  <td style="padding-top:8px;border-top:1px solid #ddd;text-align:right;font-weight:bold">{OrderFormat.Vnd(group.GrandTotal)}</td></tr>
            </table>
            <p><strong>Thanh toán:</strong> {Html.Encode(OrderFormat.Method(group.PaymentMethod))}<br />
               <strong>Người nhận:</strong> {Html.Encode(group.RecipientName)} · {Html.Encode(group.Phone)}<br />
               <strong>Địa chỉ:</strong> {Html.Encode(group.Address)}</p>
            {Button(link, "Xem đơn hàng")}
            """);
        var plain = $"""
            Xin chào {recipientName},

            BookHaven đã nhận đơn hàng {group.Code} lúc {OrderFormat.Time(group.CreatedAt)}.

            {text}
            Tổng thanh toán: {OrderFormat.Vnd(group.GrandTotal)}
            Thanh toán: {OrderFormat.Method(group.PaymentMethod)}
            Người nhận: {group.RecipientName} · {group.Phone}
            Địa chỉ: {group.Address}

            Xem đơn hàng: {link}
            — BookHaven
            """;
        return (subject, html, plain);
    }

    private static string Button(string? link, string label) => string.IsNullOrEmpty(link) ? "" : $"""
        <p style="margin:24px 0"><a href="{Html.Encode(link)}" style="background:#c9a35c;color:#1b1b1b;padding:10px 18px;border-radius:6px;text-decoration:none;font-weight:bold">{Html.Encode(label)}</a></p>
        """;

    private static string Layout(string heading, string body) => $"""
        <!DOCTYPE html>
        <html lang="vi"><body style="margin:0;background:#f4f1ea;font-family:Segoe UI,Arial,sans-serif;color:#222">
          <div style="max-width:600px;margin:0 auto;padding:24px">
            <p style="font-weight:bold;letter-spacing:.08em;color:#8a6d2f;margin:0 0 12px">FOLIOM · BOOKHAVEN</p>
            <div style="background:#fff;border-radius:8px;padding:24px">
              <h1 style="font-size:20px;margin:0 0 16px">{Html.Encode(heading)}</h1>
              {body}
            </div>
            <p style="font-size:12px;color:#777;margin-top:16px">Email tự động từ BookHaven (đồ án môn Công nghệ .NET). Vui lòng không trả lời email này.</p>
          </div>
        </body></html>
        """;
}
