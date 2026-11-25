using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Common;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Accounts;

public class ShopApplicationForm
{
    [Required(ErrorMessage = "Vui lòng nhập tên shop.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Tên shop từ {2} đến {1} ký tự.")]
    [Display(Name = "Tên shop")]
    public string Name { get; set; } = "";

    [Display(Name = "Loại hình kinh doanh")]
    public BusinessType BusinessType { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã số thuế.")]
    [RegularExpression(@"^(\d{10}|\d{12}|\d{10}-\d{3})$", ErrorMessage = "Mã số thuế gồm 10 số, 12 số (số CCCD) hoặc dạng 10 số-3 số.")]
    [Display(Name = "Mã số thuế")]
    public string TaxCode { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên ngân hàng.")]
    [StringLength(100)]
    [Display(Name = "Ngân hàng")]
    public string BankName { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập số tài khoản.")]
    [RegularExpression(@"^\d{6,20}$", ErrorMessage = "Số tài khoản gồm 6–20 chữ số.")]
    [Display(Name = "Số tài khoản")]
    public string BankAccountNumber { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên chủ tài khoản.")]
    [StringLength(100)]
    [Display(Name = "Chủ tài khoản")]
    public string BankAccountHolder { get; set; } = "";

    [Display(Name = "Ảnh giấy tờ (CCCD hoặc giấy phép kinh doanh)")]
    public IFormFile? Document { get; set; }

    public bool AgreeTerms { get; set; }
}

public class SellerShopUpdateForm
{
    [Required(ErrorMessage = "Vui lòng nhập tên shop.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Tên shop từ {2} đến {1} ký tự.")]
    [Display(Name = "Tên shop")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên ngân hàng.")]
    [StringLength(100)]
    [Display(Name = "Ngân hàng nhận chi trả")]
    public string BankName { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập số tài khoản.")]
    [RegularExpression(@"^\d{6,20}$", ErrorMessage = "Số tài khoản gồm 6–20 chữ số.")]
    [Display(Name = "Số tài khoản")]
    public string BankAccountNumber { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên chủ tài khoản.")]
    [StringLength(100)]
    [Display(Name = "Chủ tài khoản")]
    public string BankAccountHolder { get; set; } = "";
}

/// <summary>SEL-01 (người bán nộp hồ sơ) + ADM-01 (Admin duyệt / yêu cầu bổ sung / từ chối).</summary>
public class ShopProfileService(ApplicationDbContext db, UserManager<ApplicationUser> users,
    ShopDocumentStore documents, TimeProvider clock, ILogger<ShopProfileService> logger)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public Task<Shop?> GetByOwnerAsync(string ownerId, CancellationToken ct = default) =>
        db.Shops.AsNoTracking().SingleOrDefaultAsync(s => s.OwnerId == ownerId, ct);

    public async Task SubmitAsync(string ownerId, ShopApplicationForm form, CancellationToken ct = default)
    {
        if (!form.AgreeTerms)
            throw new ValidationException("Bạn cần đồng ý Điều khoản dành cho Người bán.");

        // Cookie đăng nhập có thể còn giữ Id của tài khoản đã bị xóa (ví dụ sau khi xóa database demo)
        if (!await db.Users.AnyAsync(u => u.Id == ownerId, ct))
            throw new ValidationException("Phiên đăng nhập không còn hợp lệ. Vui lòng đăng xuất rồi đăng nhập lại.");

        var shop = await db.Shops.SingleOrDefaultAsync(s => s.OwnerId == ownerId, ct);
        if (shop is { Status: ShopStatus.Pending })
            throw new ValidationException("Hồ sơ đang chờ duyệt, chưa sửa được lúc này.");
        if (shop is { Status: ShopStatus.Approved })
            throw new ValidationException("Shop của bạn đã được duyệt.");
        if (form.Document is null && string.IsNullOrEmpty(shop?.DocumentPath))
            throw new ValidationException("Vui lòng tải lên ảnh giấy tờ.");

        var name = form.Name.Trim();
        if (await db.Shops.AnyAsync(s => s.OwnerId != ownerId && s.Name == name, ct))
            throw new ValidationException("Tên shop đã có người dùng, vui lòng chọn tên khác.");

        var isNew = shop is null;
        shop ??= new Shop { OwnerId = ownerId, CreatedAt = Now };
        string? oldDocument = null;
        if (form.Document is not null)
        {
            oldDocument = isNew ? null : shop.DocumentPath;
            shop.DocumentPath = await documents.SaveAsync(form.Document, ct);
        }

        shop.Name = name;
        shop.BusinessType = form.BusinessType;
        shop.TaxCode = form.TaxCode.Trim();
        shop.BankName = form.BankName.Trim();
        shop.BankAccountNumber = form.BankAccountNumber.Trim();
        shop.BankAccountHolder = form.BankAccountHolder.Trim().ToUpperInvariant();
        shop.TermsAcceptedAt = Now;
        shop.SubmittedAt = Now;
        shop.Status = ShopStatus.Pending;
        shop.ReviewNote = null;
        shop.ReviewedById = null;
        shop.ReviewedAt = null;

        if (isNew) db.Shops.Add(shop);
        await db.SaveChangesAsync(ct);
        documents.Delete(oldDocument);   // nộp lại kèm ảnh mới thì xóa ảnh cũ
        logger.LogInformation("Tài khoản {UserId} nộp hồ sơ shop {ShopId}", ownerId, shop.Id);
        // Bước 5 (BUY-13): gửi thông báo cho Admin
    }

    /// <summary>Cập nhật tên shop và tài khoản ngân hàng cho shop đã duyệt trong Seller Center.</summary>
    public async Task UpdateApprovedAsync(string ownerId, SellerShopUpdateForm form, CancellationToken ct = default)
    {
        var shop = await db.Shops.SingleOrDefaultAsync(s => s.OwnerId == ownerId, ct)
            ?? throw new ValidationException("Bạn chưa có hồ sơ shop.");
        if (shop.Status != ShopStatus.Approved)
            throw new ValidationException("Chỉ shop đã được duyệt mới có thể cập nhật thông tin tại đây.");

        var name = form.Name.Trim();
        if (name.Length is < 3 or > 150)
            throw new ValidationException("Tên shop từ 3 đến 150 ký tự.");
        if (await db.Shops.AnyAsync(s => s.OwnerId != ownerId && s.Name == name, ct))
            throw new ValidationException("Tên shop đã có người dùng, vui lòng chọn tên khác.");

        shop.Name = name;
        shop.BankName = form.BankName.Trim();
        shop.BankAccountNumber = form.BankAccountNumber.Trim();
        shop.BankAccountHolder = form.BankAccountHolder.Trim().ToUpperInvariant();
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seller {UserId} cập nhật thông tin shop {ShopId}", ownerId, shop.Id);
    }

    // ===== ADM-01 =====

    public Task<List<Shop>> ListAsync(ShopStatus? status, CancellationToken ct = default) =>
        db.Shops.AsNoTracking().Include(s => s.Owner)
            .Where(s => status == null || s.Status == status)
            .OrderBy(s => s.SubmittedAt)
            .ToListAsync(ct);

    public Task<Shop?> GetAsync(int id, CancellationToken ct = default) =>
        db.Shops.AsNoTracking().Include(s => s.Owner).SingleOrDefaultAsync(s => s.Id == id, ct);

    public async Task ApproveAsync(int id, string adminId, CancellationToken ct = default)
    {
        var shop = await LoadPendingAsync(id, ct);
        var owner = await users.FindByIdAsync(shop.OwnerId)
            ?? throw new ValidationException("Không tìm thấy tài khoản chủ shop.");

        shop.Status = ShopStatus.Approved;
        shop.ReviewNote = null;
        shop.ReviewedById = adminId;
        shop.ReviewedAt = Now;
        await db.SaveChangesAsync(ct);

        if (!await users.IsInRoleAsync(owner, Roles.Seller))
        {
            var result = await users.AddToRoleAsync(owner, Roles.Seller);
            if (!result.Succeeded)
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }
        logger.LogInformation("Admin {AdminId} duyệt shop {ShopId}", adminId, id);
        // Bước 5 (BUY-13): thông báo cho chủ shop
    }

    public Task RequestMoreInfoAsync(int id, string adminId, string? note, CancellationToken ct = default) =>
        DecideAsync(id, adminId, note, ShopStatus.NeedsMoreInfo, ct);

    public Task RejectAsync(int id, string adminId, string? note, CancellationToken ct = default) =>
        DecideAsync(id, adminId, note, ShopStatus.Rejected, ct);

    private async Task DecideAsync(int id, string adminId, string? note, ShopStatus status, CancellationToken ct)
    {
        note = note?.Trim();
        if (string.IsNullOrEmpty(note) || note.Length < 5)
            throw new ValidationException("Vui lòng ghi lý do (ít nhất 5 ký tự).");
        if (note.Length > 500)
            throw new ValidationException("Lý do tối đa 500 ký tự.");

        var shop = await LoadPendingAsync(id, ct);
        shop.Status = status;
        shop.ReviewNote = note;
        shop.ReviewedById = adminId;
        shop.ReviewedAt = Now;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Admin {AdminId} chuyển shop {ShopId} sang {Status}", adminId, id, status);
        // Bước 5 (BUY-13): thông báo cho chủ shop kèm lý do
    }

    private async Task<Shop> LoadPendingAsync(int id, CancellationToken ct) =>
        await db.Shops.SingleOrDefaultAsync(s => s.Id == id, ct) is { Status: ShopStatus.Pending } shop
            ? shop
            : throw new ValidationException("Hồ sơ không còn ở trạng thái chờ duyệt.");
}