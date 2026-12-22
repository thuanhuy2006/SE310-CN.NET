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
});

// MỚI: tự kiểm tra anti-forgery token cho mọi POST (NFR-06)
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.ModelBindingMessageProvider.UseVietnamese();
});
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
    if (sqlite)
    {
        await db.Database.EnsureCreatedAsync();
        // EnsureCreated không thêm cột vào file cũ, nên báo cách xử lý thay vì để lỗi SQL khó hiểu.
        try { _ = await db.EbookFiles.AsNoTracking().FirstOrDefaultAsync(); }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("no such"))
        {
            throw new InvalidOperationException("File database demo SQLite được tạo từ bản code cũ, thiếu cột mới. " +
                "Đổi tên hoặc xóa file src/BookHaven.Web/bookhaven-demo.db rồi chạy lại để tạo database mới.", ex);
        }
    }
    await AdminBootstrap.InitializeAsync(scope.ServiceProvider, app.Configuration);
    if (sqlite) await OrderingDemoSeed.InitializeAsync(scope.ServiceProvider, app.Configuration);
    if (sqlite) await CatalogDemoSeed.InitializeAsync(scope.ServiceProvider);   // UI-02 (Hiệp): tác giả, mô tả, ảnh bìa sách demo
    if (sqlite) await AccountsDemoSeed.InitializeAsync(scope.ServiceProvider, app.Configuration);   // Hiệp: shop mẫu + tài khoản test (docs/test-accounts.md)
    if (sqlite) await StorefrontDemoSeed.InitializeAsync(scope.ServiceProvider, app.Configuration);
    if (sqlite) await PendingBooksDemoSeed.InitializeAsync(scope.ServiceProvider);   // ADM-02: 3 sách chờ duyệt của Shop Test để demo
    if (sqlite) await EbookDemoSeed.InitializeAsync(scope.ServiceProvider);          // P3-05: PDF + giấy tờ mẫu cho SKU ebook (gọi sau cùng)
}
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStatusCodePagesWithReExecute("/Home/HttpStatus", "?code={0}");   // NFR-12: trang 404/403... tiếng Việt (phải trước UseRouting)
app.UseIdentityPageAllowList();
app.UseStaticFiles();      // MỚI: phục vụ ảnh upload lúc chạy (wwwroot/uploads); MapStaticAssets chỉ phục vụ file có sẵn lúc build
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllers();
app.MapControllerRoute("areas", "{area:exists}/{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.Run();