using BookHaven.Web.Common;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Accounts;

/// <summary>Một thông báo cần tạo. SendEmail = true thì gửi kèm email (EmailHtml/EmailText rỗng thì dùng mẫu chung).</summary>
public record NotificationRequest(string UserId, NotificationType Type, int? RefId, string Title, string Message, string? LinkUrl)
{
    public bool SendEmail { get; init; }
    public string? EmailSubject { get; init; }
    public string? EmailHtml { get; init; }
    public string? EmailText { get; init; }
}

/// <summary>BUY-13: lưu thông báo web + xếp email vào hàng đợi; đọc / đánh dấu đã đọc cho trang Thông báo và chuông.</summary>
public class NotificationCenter(ApplicationDbContext db, IEmailOutbox outbox, IOptions<EmailOptions> emailOptions,
    TimeProvider clock, ILogger<NotificationCenter> logger)
{
    public const int PageSize = 20;
    private const int TitleMax = 150, MessageMax = 500;

    /// <summary>Lưu các thông báo trong 1 lần SaveChanges, sau đó mới xếp email (email không đi nếu lưu lỗi).</summary>
    public async Task NotifyAsync(IEnumerable<NotificationRequest> requests, CancellationToken ct = default)
    {
        var list = requests.Where(r => !string.IsNullOrEmpty(r.UserId)).ToList();
        if (list.Count == 0) return;

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var r in list)
        {
            db.Notifications.Add(new Notification
            {
                UserId = r.UserId, Type = r.Type, RefId = r.RefId,
                Title = Cut(r.Title, TitleMax), Message = Cut(r.Message, MessageMax),
                LinkUrl = IsLocalPath(r.LinkUrl) ? r.LinkUrl : null, CreatedAt = now
            });
        }
        await db.SaveChangesAsync(ct);

        var emailUsers = list.Where(r => r.SendEmail).Select(r => r.UserId).Distinct().ToList();
        if (emailUsers.Count == 0) return;
        var recipients = await db.Users.AsNoTracking().Where(u => emailUsers.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.FullName }).ToDictionaryAsync(u => u.Id, ct);
        var baseUrl = emailOptions.Value.AppBaseUrl;
        foreach (var r in list.Where(r => r.SendEmail))
        {
            if (!recipients.TryGetValue(r.UserId, out var user) || string.IsNullOrWhiteSpace(user.Email)) continue;
            var name = string.IsNullOrWhiteSpace(user.FullName) ? user.Email : user.FullName;
            var link = string.IsNullOrEmpty(r.LinkUrl) ? null : EmailTemplates.AbsoluteUrl(baseUrl, r.LinkUrl);
            var (html, text) = r.EmailHtml is not null && r.EmailText is not null
                ? (r.EmailHtml, r.EmailText)
                : EmailTemplates.Simple(name, r.Title, r.Message, link);
            outbox.Enqueue(new EmailMessage(user.Email, name, r.EmailSubject ?? "[BookHaven] " + r.Title, html, text));
        }
    }

    public Task NotifyAsync(NotificationRequest request, CancellationToken ct = default) => NotifyAsync([request], ct);

    /// <summary>Gửi cho mọi tài khoản Admin.</summary>
    public async Task NotifyAdminsAsync(NotificationType type, int? refId, string title, string message, string? link,
        CancellationToken ct = default)
    {
        var adminIds = await AdminIdsAsync(ct);
        await NotifyAsync(adminIds.Select(id => new NotificationRequest(id, type, refId, title, message, link)), ct);
    }

    /// <summary>Dùng ở các luồng nghiệp vụ: lỗi thông báo chỉ ghi log, không làm hỏng thao tác chính.</summary>
    public async Task TryAsync(Func<NotificationCenter, Task> send, string what)
    {
        try { await send(this); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không tạo được thông báo: {What}", what);
            // Bỏ các thông báo chưa lưu được để lần SaveChanges sau của request không bị lỗi theo
            foreach (var entry in db.ChangeTracker.Entries<Notification>().Where(e => e.State == EntityState.Added).ToList())
                entry.State = EntityState.Detached;
        }
    }

    public Task<int> UnreadCountAsync(string userId, CancellationToken ct = default) =>
        db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead, ct);

    public async Task<(List<Notification> Items, int Total)> ListAsync(string userId, int page, CancellationToken ct = default)
    {
        page = Paging.Clamp(page);
        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return (items, total);
    }

    /// <summary>Đánh dấu đã đọc và trả về link cần mở. null nếu không phải thông báo của userId.</summary>
    public async Task<Notification?> OpenAsync(string userId, int id, CancellationToken ct = default)
    {
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.UserId == userId, ct);
        if (notification is null) return null;
        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }
        return notification;
    }

    public async Task<int> MarkAllReadAsync(string userId, CancellationToken ct = default)
    {
        var unread = await db.Notifications.Where(n => n.UserId == userId && !n.IsRead).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var n in unread) { n.IsRead = true; n.ReadAt = now; }
        await db.SaveChangesAsync(ct);
        return unread.Count;
    }

    internal Task<List<string>> AdminIdsAsync(CancellationToken ct) =>
        (from ur in db.UserRoles
         join r in db.Roles on ur.RoleId equals r.Id
         where r.Name == Roles.Admin
         select ur.UserId).Distinct().ToListAsync(ct);

    /// <summary>Chỉ nhận đường dẫn nội bộ dạng "/x", chặn "//host" và "/\host" (chống chuyển hướng ra ngoài).</summary>
    public static bool IsLocalPath(string? url) =>
        !string.IsNullOrEmpty(url) && url.Length <= 300 && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'));

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
