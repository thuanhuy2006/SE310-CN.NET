using System.Text.RegularExpressions;

namespace BookHaven.Web.Services.Storefront;

/// <summary>
/// UI-04 (BUY-05): link trang chi tiết sách /sach/{slug}-{id}. Id là khóa thật; slug chỉ để đọc cho đẹp,
/// lấy từ tên sách không dấu (Product.NormalizedTitle): khoảng trắng → "-", bỏ ký tự lạ.
/// Dùng trong view: &lt;a asp-route="@BookLinks.RouteName" asp-route-slug="@BookLinks.Slug(title)" asp-route-id="@id"&gt;.
/// </summary>
public static partial class BookLinks
{
    public const string RouteName = "BookDetail";

    /// <summary>Slug từ tên sách gốc (có dấu) — cho thẻ sách, giỏ hàng, Tủ ebook.</summary>
    public static string Slug(string? title) => FromNormalized(VietnameseSearch.Normalize(title));

    /// <summary>Slug từ Product.NormalizedTitle (đã bỏ dấu, chữ thường).</summary>
    public static string FromNormalized(string? normalizedTitle)
    {
        var slug = NotSlugChars().Replace(normalizedTitle ?? "", "-").Trim('-');
        return slug.Length == 0 ? "sach" : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlugChars();
}
