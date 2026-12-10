namespace BookHaven.Web.Models.Catalog;

/// <summary>
/// ADM-02 / BR-15: trạng thái kiểm duyệt sách. Lưu dạng chuỗi.
/// Approved là giá trị mặc định để dữ liệu cũ, seed và các bộ kiểm tra cũ không đổi;
/// sách seller mới tạo được đặt Pending rõ ràng (SellerCatalogService.CreateAsync).
/// </summary>
public enum ModerationStatus { Approved, Pending, Rejected, Removed }

public static class ProductVisibility
{
    /// <summary>
    /// Điều kiện dùng chung cho mọi chỗ phía người mua (trang chủ, tìm kiếm, trang shop, chi tiết, giỏ, checkout):
    /// seller đang bật bán VÀ Admin đã duyệt.
    /// </summary>
    public static IQueryable<Product> WhereVisible(this IQueryable<Product> query) =>
        query.Where(p => p.IsPublished && p.ModerationStatus == ModerationStatus.Approved);

    /// <summary>Cùng điều kiện cho 1 đối tượng đã nạp (giỏ hàng, checkout).</summary>
    public static bool IsVisible(this Product product) =>
        product.IsPublished && product.ModerationStatus == ModerationStatus.Approved;
}
