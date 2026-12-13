using System.ComponentModel.DataAnnotations;

namespace BookHaven.Web.Models.Catalog;

/// <summary>
/// SEL-11: tệp PDF phát hành và ảnh giấy tờ quyền phân phối của 1 SKU ebook (quan hệ 1-1).
/// Tên tệp lưu trên đĩa là GUID trong App_Data/ebooks (ngoài wwwroot).
/// </summary>
public class EbookFile
{
    public int Id { get; set; }
    public int SkuId { get; set; }
    public Sku Sku { get; set; } = null!;

    [Required, StringLength(100)]
    public string StoredName { get; set; } = "";

    [Required, StringLength(255)]
    public string OriginalName { get; set; } = "";

    public long SizeBytes { get; set; }

    [Required, StringLength(100)]
    public string LicenseImageName { get; set; } = "";

    public DateTime UploadedAt { get; set; }
}

/// <summary>
/// BUY-18 / BR-17: quyền đọc và tải ebook cho từng đơn con đã thanh toán/hoàn tất.
/// Unique (OrderId, SkuId) bảo đảm cấp quyền idempotent; tối đa 5 lượt tải xuống mỗi license.
/// </summary>
public class EbookLicense
{
    public int Id { get; set; }

    [Required]
    public string BuyerId { get; set; } = "";

    public int SkuId { get; set; }
    public int OrderId { get; set; }
    public DateTime GrantedAt { get; set; }
    public int DownloadCount { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime? RevokedAt { get; set; }
}
