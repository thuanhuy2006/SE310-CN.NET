using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Accounts;

public class AddressForm
{
    [Required(ErrorMessage = "Vui lòng nhập tên người nhận.")]
    [StringLength(100, ErrorMessage = "Tên người nhận tối đa {1} ký tự.")]
    [Display(Name = "Người nhận")]
    public string RecipientName { get; set; } = "";

    // Cùng quy tắc với CheckoutForm.Phone (BUY-08) để địa chỉ đã lưu luôn đặt hàng được.
    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [RegularExpression(@"^(0|\+84)\d{9,10}$", ErrorMessage = "Số điện thoại không hợp lệ.")]
    [Display(Name = "Số điện thoại")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tỉnh / thành phố.")]
    [StringLength(60, ErrorMessage = "Tỉnh / thành phố tối đa {1} ký tự.")]
    [Display(Name = "Tỉnh / Thành phố")]
    public string Province { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập phường / xã.")]
    [StringLength(60, ErrorMessage = "Phường / xã tối đa {1} ký tự.")]
    [Display(Name = "Phường / Xã / Đặc khu")]
    public string Ward { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập số nhà, tên đường.")]
    [StringLength(150, ErrorMessage = "Số nhà, tên đường tối đa {1} ký tự.")]
    [Display(Name = "Số nhà, tên đường")]
    public string Street { get; set; } = "";

    [Display(Name = "Đặt làm địa chỉ mặc định")]
    public bool IsDefault { get; set; }
}

/// <summary>BUY-09: sổ địa chỉ của người mua. Mọi hàm đều lọc theo userId nên không đọc/sửa được địa chỉ của người khác.</summary>
public interface IAddressService
{
    /// <summary>Địa chỉ mặc định đứng đầu, sau đó mới nhất trước.</summary>
    Task<List<Address>> ListAsync(string userId, CancellationToken ct = default);
    Task<Address?> GetAsync(string userId, int id, CancellationToken ct = default);
    Task<Address?> GetDefaultAsync(string userId, CancellationToken ct = default);
    /// <summary>Địa chỉ đầu tiên tự động là mặc định.</summary>
    Task<Address> CreateAsync(string userId, AddressForm form, CancellationToken ct = default);
    /// <summary>Trả về false nếu không có địa chỉ này trong sổ của userId.</summary>
    Task<bool> UpdateAsync(string userId, int id, AddressForm form, CancellationToken ct = default);
    Task<bool> SetDefaultAsync(string userId, int id, CancellationToken ct = default);
    /// <summary>Xóa địa chỉ mặc định thì địa chỉ mới nhất còn lại tự thành mặc định.</summary>
    Task<bool> DeleteAsync(string userId, int id, CancellationToken ct = default);
}

public class AddressService(ApplicationDbContext db, TimeProvider clock, ILogger<AddressService> logger) : IAddressService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public Task<List<Address>> ListAsync(string userId, CancellationToken ct = default) =>
        db.Addresses.AsNoTracking().Where(a => a.UserId == userId)
            .OrderByDescending(a => a.IsDefault).ThenByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .ToListAsync(ct);

    public Task<Address?> GetAsync(string userId, int id, CancellationToken ct = default) =>
        db.Addresses.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id && a.UserId == userId, ct);

    public Task<Address?> GetDefaultAsync(string userId, CancellationToken ct = default) =>
        db.Addresses.AsNoTracking().Where(a => a.UserId == userId && a.IsDefault)
            .OrderByDescending(a => a.Id).FirstOrDefaultAsync(ct);

    public async Task<Address> CreateAsync(string userId, AddressForm form, CancellationToken ct = default)
    {
        Validate(form);
        // Cookie đăng nhập có thể còn giữ Id của tài khoản đã bị xóa (ví dụ sau khi xóa database demo)
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
            throw new ValidationException("Phiên đăng nhập không còn hợp lệ. Vui lòng đăng xuất rồi đăng nhập lại.");

        var existing = await db.Addresses.Where(a => a.UserId == userId).ToListAsync(ct);
        if (existing.Count >= Address.MaxPerUser)
            throw new ValidationException($"Sổ địa chỉ tối đa {Address.MaxPerUser} địa chỉ. Hãy xóa bớt địa chỉ cũ.");

        var address = new Address { UserId = userId, CreatedAt = Now };
        Apply(address, form);
        var makeDefault = existing.Count == 0 || form.IsDefault;
        if (makeDefault) foreach (var other in existing) other.IsDefault = false;
        address.IsDefault = makeDefault;

        db.Addresses.Add(address);
        await db.SaveChangesAsync(ct);   // 1 lần SaveChanges = 1 transaction: không lúc nào có 2 địa chỉ mặc định
        logger.LogInformation("Tài khoản {UserId} thêm địa chỉ {AddressId}", userId, address.Id);
        return address;
    }

    public async Task<bool> UpdateAsync(string userId, int id, AddressForm form, CancellationToken ct = default)
    {
        Validate(form);
        var all = await db.Addresses.Where(a => a.UserId == userId).ToListAsync(ct);
        var address = all.SingleOrDefault(a => a.Id == id);
        if (address is null) return false;

        Apply(address, form);
        // Bỏ tick "mặc định" trên chính địa chỉ mặc định thì vẫn giữ mặc định: sổ địa chỉ luôn có 1 địa chỉ mặc định.
        if (form.IsDefault) MarkDefault(all, address);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> SetDefaultAsync(string userId, int id, CancellationToken ct = default)
    {
        var all = await db.Addresses.Where(a => a.UserId == userId).ToListAsync(ct);
        var address = all.SingleOrDefault(a => a.Id == id);
        if (address is null) return false;

        MarkDefault(all, address);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteAsync(string userId, int id, CancellationToken ct = default)
    {
        var all = await db.Addresses.Where(a => a.UserId == userId).ToListAsync(ct);
        var address = all.SingleOrDefault(a => a.Id == id);
        if (address is null) return false;

        db.Addresses.Remove(address);
        if (address.IsDefault)
        {
            var next = all.Where(a => a.Id != id).OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).FirstOrDefault();
            if (next is not null) MarkDefault(all, next);
        }
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Tài khoản {UserId} xóa địa chỉ {AddressId}", userId, id);
        return true;
    }

    private void MarkDefault(List<Address> all, Address target)
    {
        foreach (var a in all) a.IsDefault = a.Id == target.Id;
        target.UpdatedAt = Now;
    }

    private void Apply(Address address, AddressForm form)
    {
        address.RecipientName = form.RecipientName.Trim();
        address.Phone = form.Phone.Trim();
        address.Province = form.Province.Trim();
        address.Ward = form.Ward.Trim();
        address.Street = form.Street.Trim();
        address.UpdatedAt = Now;
    }

    /// <summary>Kiểm tra lại ở service (không chỉ dựa vào ModelState của controller).</summary>
    private static void Validate(AddressForm form)
    {
        form.RecipientName = form.RecipientName?.Trim() ?? "";
        form.Phone = form.Phone?.Trim() ?? "";
        form.Province = form.Province?.Trim() ?? "";
        form.Ward = form.Ward?.Trim() ?? "";
        form.Street = form.Street?.Trim() ?? "";
        Validator.ValidateObject(form, new ValidationContext(form), validateAllProperties: true);
    }
}
