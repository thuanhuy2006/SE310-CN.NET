using System.ComponentModel.DataAnnotations;

namespace BookHaven.Web.Models.Accounts;

public enum BusinessType
{
    [Display(Name = "Cá nhân")] Individual,
    [Display(Name = "Hộ kinh doanh")] HouseholdBusiness,
    [Display(Name = "Doanh nghiệp")] Company
}

public enum ShopStatus { Pending, NeedsMoreInfo, Approved, Rejected }

/// <summary>
/// SEL-01: hồ sơ shop, 1-1 với tài khoản seller (OwnerId duy nhất).
/// Các module khác vẫn dùng SellerId = Id tài khoản như cũ; Shop chỉ bổ sung thông tin.
/// </summary>
public class Shop
{
    public int Id { get; set; }
    [Required] public string OwnerId { get; set; } = "";
    public ApplicationUser Owner { get; set; } = null!;

    [Required, StringLength(150)] public string Name { get; set; } = "";
    public BusinessType BusinessType { get; set; }
    [Required, StringLength(20)] public string TaxCode { get; set; } = "";
    /// <summary>Tên tệp ảnh giấy tờ trong App_Data (ngoài wwwroot) — chỉ Admin xem được (NFR-08).</summary>
    [StringLength(100)] public string DocumentPath { get; set; } = "";
    [Required, StringLength(100)] public string BankName { get; set; } = "";
    [Required, StringLength(30)] public string BankAccountNumber { get; set; } = "";
    [Required, StringLength(100)] public string BankAccountHolder { get; set; } = "";

    public ShopStatus Status { get; set; } = ShopStatus.Pending;
    [StringLength(500)] public string? ReviewNote { get; set; }
    public string? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }

    public DateTime TermsAcceptedAt { get; set; }
    public DateTime SubmittedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public static class ShopText
{
    public static string Status(ShopStatus s) => s switch
    {
        ShopStatus.Pending => "Chờ duyệt",
        ShopStatus.NeedsMoreInfo => "Cần bổ sung",
        ShopStatus.Approved => "Đã duyệt",
        ShopStatus.Rejected => "Bị từ chối",
        _ => s.ToString()
    };

    public static string Badge(ShopStatus s) => s switch
    {
        ShopStatus.Pending => "text-bg-warning",
        ShopStatus.NeedsMoreInfo => "text-bg-info",
        ShopStatus.Approved => "text-bg-success",
        ShopStatus.Rejected => "text-bg-danger",
        _ => "text-bg-secondary"
    };

    public static string Business(BusinessType b) => b switch
    {
        BusinessType.Individual => "Cá nhân",
        BusinessType.HouseholdBusiness => "Hộ kinh doanh",
        BusinessType.Company => "Doanh nghiệp",
        _ => b.ToString()
    };
}