using System.ComponentModel.DataAnnotations;

namespace BookHaven.Web.Models.Storefront;

/// <summary>
/// BUY-12: đánh giá sao + nhận xét. BR-13: chỉ người mua đã nhận hàng (Order.DeliveredAt có giá trị)
/// mới được đánh giá, 1 lần/sản phẩm/đơn — ràng buộc duy nhất (OrderId, ProductId) là chốt chặn cuối
/// (xem ApplicationDbContext.Storefront.cs), ReviewService chỉ là lớp kiểm tra thân thiện phía trước.
/// </summary>
public class Review
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    [Required]
    public string BuyerId { get; set; } = "";
    /// <summary>Lưu kèm để trang shop tính đánh giá trung bình không cần join Order.</summary>
    [Required]
    public string SellerId { get; set; } = "";
    [Range(1, 5)]
    public int Rating { get; set; }
    [StringLength(2000)]
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>ADM-09: banner trang chủ.</summary>
public class Banner
{
    public int Id { get; set; }
    [Required, StringLength(150)]
    public string Title { get; set; } = "";
    [Required, StringLength(300)]
    public string ImagePath { get; set; } = "";
    [StringLength(300)]
    public string? LinkUrl { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>ADM-09: trang chính sách tĩnh (quy chế hoạt động, đổi trả, bảo mật...), nội dung do Admin biên tập.</summary>
public class StaticPage
{
    public int Id { get; set; }
    [Required, StringLength(80)]
    public string Slug { get; set; } = "";
    [Required, StringLength(150)]
    public string Title { get; set; } = "";
    [Required]
    public string Content { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
