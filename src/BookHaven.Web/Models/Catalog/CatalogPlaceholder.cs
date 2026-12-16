using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Models.Catalog;

// TẠM THỜI — bản giả của Product/SKU (SEL-02, Thắng sở hữu) để module giỏ hàng/đơn hàng chạy độc lập.
// Khi SEL-02 merge: xóa file này, giữ các cột module đơn hàng đang dùng:
//   Product: Id, Title, CategoryId, SellerId, IsPublished
//   Sku: Id, ProductId, Name, Format, Price (long, VND), Stock (null = không giới hạn, dùng cho ebook), RowVersion
// Tồn kho được trừ bằng UPDATE có điều kiện "Stock >= qty" (xem CheckoutService), nên vẫn an toàn khi đổi sang rowversion SQL Server.
// Tài (BUY-02/03/04/06, ADM-09) thêm 4 cột cho storefront/tìm kiếm — giữ lại khi SEL-02 merge:
//   NormalizedTitle (tìm không dấu, xem Services/Storefront/VietnameseSearch — set lại mỗi khi Title đổi)
//   IsFeatured, FeaturedSortOrder (ADM-09 sách nổi bật), CreatedAt (sắp xếp "mới nhất")
// UI-02 (Hiệp): thêm thông tin sách theo SEL-02 / mục 9 requirement — Author (+ NormalizedAuthor để tìm không dấu),
//   Publisher, PublishYear, PageCount, Isbn (chỉ chữ số, bỏ dấu gạch), Description, CoverImagePath (ảnh bìa seller tải lên).
//   UI-03 (Hiệp): + NormalizedPublisher để lọc NXB không dấu (BUY-04) — set lại mỗi khi Publisher đổi.
//   Tất cả đều tùy chọn để không làm hỏng dữ liệu/kiểm thử cũ.
[Index(nameof(NormalizedAuthor))]
[Index(nameof(Isbn))]
public class Product
{
    public int Id { get; set; }
    [Required, StringLength(200)]
    public string Title { get; set; } = "";
    [StringLength(200)]
    public string NormalizedTitle { get; set; } = "";
    public int CategoryId { get; set; }
    [Required]
    public string SellerId { get; set; } = "";
    public bool IsPublished { get; set; }
    public bool IsFeatured { get; set; }
    public int FeaturedSortOrder { get; set; }
    public DateTime CreatedAt { get; set; }

    [StringLength(200)]
    public string? Author { get; set; }
    [StringLength(200)]
    public string? NormalizedAuthor { get; set; }
    [StringLength(200)]
    public string? Publisher { get; set; }
    [StringLength(200)]
    public string? NormalizedPublisher { get; set; }
    public int? PublishYear { get; set; }
    public int? PageCount { get; set; }
    [StringLength(13)]
    public string? Isbn { get; set; }
    [StringLength(2000)]
    public string? Description { get; set; }
    [StringLength(300)]
    public string? CoverImagePath { get; set; }

    // ADM-02 / BR-15: kiểm duyệt sách. Mặc định Approved (xem ProductModeration.cs); sách seller mới tạo là Pending.
    public ModerationStatus ModerationStatus { get; set; } = ModerationStatus.Approved;
    /// <summary>Lý do Admin từ chối hoặc gỡ sách (seller thấy).</summary>
    [StringLength(500)]
    public string? ModerationNote { get; set; }
    public string? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }

    /// <summary>Đưa sách về chờ duyệt (sách bị từ chối đã sửa xong, hoặc thay tệp ebook). Sách đang bị gỡ thì giữ nguyên.</summary>
    public void SendToReview()
    {
        if (ModerationStatus == ModerationStatus.Removed) return;
        ModerationStatus = ModerationStatus.Pending;
    }

    public List<Sku> Skus { get; set; } = [];
}

public enum BookFormat { Physical, Ebook }

public class Sku
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    [Required, StringLength(100)]
    public string Name { get; set; } = "";
    public BookFormat Format { get; set; }
    public long Price { get; set; }
    public int? Stock { get; set; }
    public byte[]? RowVersion { get; set; }
}
