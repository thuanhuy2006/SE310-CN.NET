namespace BookHaven.Web.Infrastructure;

/// <summary>
/// Thư viện Identity UI kèm sẵn nhiều trang tiếng Anh mà BookHaven không dùng (đổi email, 2FA, xóa tài khoản...).
/// Riêng trang xóa tài khoản còn báo lỗi 500 khi người dùng đã có đơn hàng. Chỉ mở các trang nhóm đã làm lại, còn lại trả 404.
/// </summary>
public static class IdentityPageAllowList
{
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        "/Identity/Account/Login", "/Identity/Account/Logout", "/Identity/Account/Register",
        "/Identity/Account/AccessDenied", "/Identity/Account/Lockout",
        "/Identity/Account/Manage", "/Identity/Account/Manage/Index", "/Identity/Account/Manage/ChangePassword"
    };

    public static bool Blocks(PathString path) =>
        path.StartsWithSegments("/Identity/Account") && !Allowed.Contains(path.Value!.TrimEnd('/'));

    public static IApplicationBuilder UseIdentityPageAllowList(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        if (!Blocks(context.Request.Path)) return next(context);
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    });
}
