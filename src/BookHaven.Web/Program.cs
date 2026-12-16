using BookHaven.Web.Data;
using BookHaven.Web.Infrastructure;          // MỚI
using BookHaven.Web.Models.Accounts;         // MỚI
using BookHaven.Web.Services.Catalog;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;              // MỚI
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args.Where(a => a != "--seed-sql-demo").ToArray());
var sqlite = builder.Configuration["Database:Provider"] == "Sqlite";
if (sqlite && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("SQLite chỉ dùng cho demo Development.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    var connection = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Thiếu ConnectionStrings:DefaultConnection.");
    if (sqlite) options.UseSqlite(connection);
    else options.UseSqlServer(connection);
});

builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;               // BUY-01: đăng ký xong dùng được ngay
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Lockout.MaxFailedAccessAttempts = 5;                  // NFR-06: sai 5 lần thì khóa
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole>()
    .AddErrorDescriber<VietnameseIdentityErrorDescriber>()            // thông báo lỗi tiếng Việt
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.Cookie.HttpOnly = true;                                   // JavaScript không đọc được cookie đăng nhập
    var loginRedirect = options.Events.OnRedirectToLogin;
    var deniedRedirect = options.Events.OnRedirectToAccessDenied;
    options.Events.OnRedirectToLogin = context => context.Request.Path.StartsWithSegments("/api/shop")
        ? Results.Problem(statusCode: 401, title: "Cần đăng nhập.").ExecuteAsync(context.HttpContext)
        : loginRedirect(context);
    options.Events.OnRedirectToAccessDenied = context => context.Request.Path.StartsWithSegments("/api/shop")
        ? Results.Problem(statusCode: 403, title: "Cần tài khoản người mua.").ExecuteAsync(context.HttpContext)
        : deniedRedirect(context);
});

// MỚI: tự kiểm tra anti-forgery token cho mọi POST (NFR-06)
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddRazorPages();

// ===== Đăng ký service theo module — mỗi người 1 dòng =====
builder.Services.AddScoped<CategoryStore>();                       // Thắng (ADM-03)
builder.Services.AddAccountsModule(builder.Configuration);         // Hiệp   — MỚI
builder.Services.AddCatalogModule(builder.Configuration);          // SEL-02: Quản lý sách & SKU
builder.Services.AddStorefrontModule(builder.Configuration);       // Tài
builder.Services.AddOrderingModule(builder.Configuration);          // Quý
builder.Services.AddFulfillmentModule(builder.Configuration);       // Thuận

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (args.Contains("--seed-sql-demo"))
    {
        if (sqlite || !app.Environment.IsDevelopment())
            throw new InvalidOperationException("Seed SQL chỉ dành cho SQL Server Development.");
        await SqlDemoSeed.RunAsync(scope.ServiceProvider, app.Configuration);
        return;
    }
    if (sqlite) await db.Database.EnsureCreatedAsync();
    await AdminBootstrap.InitializeAsync(scope.ServiceProvider, app.Configuration);
    if (sqlite) await OrderingDemoSeed.InitializeAsync(scope.ServiceProvider, app.Configuration);
    if (sqlite) await AccountsDemoSeed.InitializeAsync(scope.ServiceProvider, app.Configuration);   // Hiệp: shop mẫu + tài khoản test (docs/test-accounts.md)
    if (sqlite) await StorefrontDemoSeed.InitializeAsync(scope.ServiceProvider, app.Configuration);
}
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStaticFiles();      // MỚI: phục vụ ảnh upload lúc chạy (wwwroot/uploads); MapStaticAssets chỉ phục vụ file có sẵn lúc build
app.UseRouting();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/shop")) context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapGet("/shop/", () =>
{
    var index = Path.Combine(app.Environment.WebRootPath, "shop", "index.html");
    return File.Exists(index) ? Results.File(index, "text/html; charset=utf-8") : Results.NotFound();
});
app.MapControllers();
app.MapControllerRoute("areas", "{area:exists}/{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.Run();