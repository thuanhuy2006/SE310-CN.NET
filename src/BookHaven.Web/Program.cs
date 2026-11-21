using BookHaven.Web.Data;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Shipping;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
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
builder.Services.AddDefaultIdentity<IdentityUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = true;
        options.Password.RequiredLength = 8;
        options.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<CategoryStore>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<ShippingOptions>(builder.Configuration.GetSection(ShippingOptions.Section));
builder.Services.AddScoped<IShippingService, FakeShippingService>();
builder.Services.AddScoped<SellerWalletService>();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    // ponytail: SQLite chỉ phục vụ demo cục bộ; dùng migration SQL Server khi ghép module.
    if (sqlite) await db.Database.EnsureCreatedAsync();
    await AdminBootstrap.InitializeAsync(scope.ServiceProvider, app.Configuration);
}
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute("areas", "{area:exists}/{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.Run();
