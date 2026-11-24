namespace BookHaven.Web.Services.Storefront;

/// <summary>Hiển thị sao cho BUY-12 (đánh giá) — dùng chung ở _ProductCard, trang shop, trang chủ.</summary>
public static class RatingDisplay
{
    public static string Stars(double? rating)
    {
        if (rating is not double value) return "";
        var filled = Math.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero), 0, 5);
        return new string('★', filled) + new string('☆', 5 - filled);
    }
}
