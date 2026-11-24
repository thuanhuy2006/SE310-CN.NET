namespace BookHaven.Web.Services.Storefront;

/// <summary>
/// TẠM THỜI — chưa có Shop entity (SEL-01, Hiệp chưa merge). Dùng phần trước @ của email làm
/// tên hiển thị shop. Khi SEL-01 merge: thay nơi gọi ResolveName bằng Shop.Name thật (một điểm sửa duy nhất).
/// </summary>
public static class SellerDisplay
{
    public static string ResolveName(string? email) =>
        string.IsNullOrWhiteSpace(email) ? "Người bán" : email.Split('@')[0];
}
