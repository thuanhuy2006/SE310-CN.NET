using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookHaven.Web.Models.Accounts;

/// <summary>
/// BUY-09: một địa chỉ nhận hàng trong sổ địa chỉ của người mua.
/// Theo địa giới hành chính 2 cấp (từ 01/7/2025): Tỉnh/Thành phố → Phường/Xã/Đặc khu, không còn Quận/Huyện.
/// </summary>
public class Address
{
    /// <summary>Số địa chỉ tối đa mỗi tài khoản.</summary>
    public const int MaxPerUser = 10;

    public int Id { get; set; }
    [Required] public string UserId { get; set; } = "";

    [Required, StringLength(100)] public string RecipientName { get; set; } = "";
    [Required, StringLength(20)] public string Phone { get; set; } = "";
    [Required, StringLength(60)] public string Province { get; set; } = "";
    [Required, StringLength(60)] public string Ward { get; set; } = "";
    [Required, StringLength(150)] public string Street { get; set; } = "";

    /// <summary>Mỗi tài khoản luôn có đúng 1 địa chỉ mặc định khi sổ địa chỉ không rỗng (AddressService bảo đảm).</summary>
    public bool IsDefault { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// Chuỗi địa chỉ đầy đủ để chép vào đơn hàng (OrderGroup.Address, tối đa 300 ký tự).
    /// Dài nhất 150 + 60 + 60 + 4 = 274 ký tự.
    /// </summary>
    [NotMapped]
    public string FullAddress => $"{Street}, {Ward}, {Province}";
}
