using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Ordering;

/// <summary>Biểu phí áp dụng tại một thời điểm, dùng để snapshot vào đơn (BR-10).</summary>
public class FeeSchedule(int? versionId, decimal defaultCommission, decimal paymentFee,
    IReadOnlyDictionary<int, decimal> categoryRates, IReadOnlyDictionary<int, int?> parents)
{
    public int? VersionId { get; } = versionId;
    public decimal DefaultCommissionPercent { get; } = defaultCommission;
    public decimal PaymentFeePercent { get; } = paymentFee;

    /// <summary>Thể loại có % riêng → dùng; không thì lấy của thể loại cha; không có nữa thì mặc định.</summary>
    public decimal CommissionPercentFor(int categoryId)
    {
        if (categoryRates.TryGetValue(categoryId, out var own)) return own;
        if (parents.TryGetValue(categoryId, out var parent) && parent is int p && categoryRates.TryGetValue(p, out var inherited)) return inherited;
        return DefaultCommissionPercent;
    }
}

/// <summary>Quý cung cấp — Thuận dùng để tính thu nhập người bán.</summary>
public interface IFeeService
{
    /// <summary>Biểu phí có hiệu lực tại thời điểm atUtc (mặc định: bây giờ).</summary>
    Task<FeeSchedule> GetScheduleAsync(DateTime? atUtc = null, CancellationToken ct = default);
}

/// <summary>Công thức phí (BR-09). Làm tròn tới đồng, nửa đồng làm tròn lên.</summary>
public static class FeeCalculator
{
    public static long Percent(long amount, decimal percent) =>
        (long)Math.Round(amount * percent / 100m, MidpointRounding.AwayFromZero);

    /// <summary>Mục 4: Thu nhập seller = Giá trị hàng − Phí hoa hồng − Phí thanh toán (phí ship do người mua trả).</summary>
    public static long SellerIncome(long itemsTotal, long commission, long paymentFee) => itemsTotal - commission - paymentFee;
}

public class FeeVersionForm
{
    [Display(Name = "Hoa hồng mặc định (%)")]
    public decimal DefaultCommissionPercent { get; set; }
    [Display(Name = "Phí thanh toán (%)")]
    public decimal PaymentFeePercent { get; set; }
    /// <summary>CategoryId → % hoa hồng; null = dùng thể loại cha hoặc mặc định.</summary>
    public Dictionary<int, decimal?> CategoryPercents { get; set; } = [];
}

public class FeeService(ApplicationDbContext db, TimeProvider clock) : IFeeService
{
    /// <summary>Mục 4: hoa hồng mặc định 5–8%, phí thanh toán 1–3% áp cho cả COD.</summary>
    public const decimal DefaultCommission = 5m;
    public const decimal DefaultPaymentFee = 2m;

    public async Task<FeeSchedule> GetScheduleAsync(DateTime? atUtc = null, CancellationToken ct = default)
    {
        var at = atUtc ?? clock.GetUtcNow().UtcDateTime;
        var version = await db.FeeVersions.AsNoTracking().Include(x => x.CategoryRates)
            .Where(x => x.EffectiveFrom <= at).OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        var parents = await db.Categories.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.ParentId, ct);
        return version is null
            ? new FeeSchedule(null, DefaultCommission, DefaultPaymentFee, new Dictionary<int, decimal>(), parents)
            : new FeeSchedule(version.Id, version.DefaultCommissionPercent, version.PaymentFeePercent,
                version.CategoryRates.ToDictionary(x => x.CategoryId, x => x.Percent), parents);
    }

    /// <summary>Các lần lưu cấu hình phí, mới nhất trước.</summary>
    public Task<List<FeeVersion>> ListAsync(CancellationToken ct = default) =>
        db.FeeVersions.AsNoTracking().Include(x => x.CategoryRates).OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Id).ToListAsync(ct);

    /// <summary>
    /// ADM-06: lưu % hoa hồng theo danh mục và % phí thanh toán, có hiệu lực ngay cho đơn đặt từ lúc này.
    /// Lưu thành bản mới (không sửa bản cũ) nên đơn đã đặt giữ nguyên mức phí đã snapshot (BR-10).
    /// </summary>
    public async Task<FeeVersion> SaveAsync(FeeVersionForm form, string? adminId, CancellationToken ct = default)
    {
        foreach (var value in new[] { form.DefaultCommissionPercent }.Concat(form.CategoryPercents.Values.OfType<decimal>()))
            if (value < 0 || value > 50 || decimal.Round(value, 2) != value)
                throw new ValidationException("Hoa hồng phải từ 0 đến 50%, tối đa 2 chữ số thập phân.");
        if (form.PaymentFeePercent < 0 || form.PaymentFeePercent > 10 || decimal.Round(form.PaymentFeePercent, 2) != form.PaymentFeePercent)
            throw new ValidationException("Phí thanh toán phải từ 0 đến 10%, tối đa 2 chữ số thập phân.");
        var categoryIds = await db.Categories.Select(x => x.Id).ToListAsync(ct);
        if (form.CategoryPercents.Keys.Except(categoryIds).Any())
            throw new ValidationException("Có thể loại không còn tồn tại. Tải lại trang.");

        var now = clock.GetUtcNow().UtcDateTime;
        var version = new FeeVersion
        {
            EffectiveFrom = now,
            DefaultCommissionPercent = form.DefaultCommissionPercent,
            PaymentFeePercent = form.PaymentFeePercent,
            CreatedAt = now,
            CreatedBy = adminId,
            CategoryRates = form.CategoryPercents.Where(x => x.Value is not null)
                .Select(x => new CategoryCommission { CategoryId = x.Key, Percent = x.Value!.Value }).ToList()
        };
        db.FeeVersions.Add(version);
        await db.SaveChangesAsync(ct);
        return version;
    }
}
