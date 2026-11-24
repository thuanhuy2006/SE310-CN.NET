using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BookHaven.Web.Services.Storefront;

/// <summary>
/// BUY-03: chuẩn hóa chuỗi tiếng Việt để tìm không dấu. Lowercase trước, bỏ dấu thanh/phụ âm
/// ghép qua NFD, rồi map riêng đ/Đ vì ký tự này không phải tổ hợp NFD của "d" + dấu.
/// Dùng để: (a) tính Product.NormalizedTitle lúc tạo/sửa sách (xem CatalogPlaceholder.cs),
/// (b) chuẩn hóa từ khóa người dùng nhập trước khi so khớp NormalizedTitle.Contains(...).
/// </summary>
public static partial class VietnameseSearch
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var lower = text.Trim().ToLowerInvariant().Replace('đ', 'd');
        var decomposed = lower.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c);
        }
        var composed = sb.ToString().Normalize(NormalizationForm.FormC);
        return CollapseWhitespace().Replace(composed, " ").Trim();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex CollapseWhitespace();
}
