using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookHaven.Web.Services.Storefront;

public static class StorefrontServiceCollectionExtensions
{
    /// <summary>Đăng ký module storefront / tìm kiếm / đánh giá / nội dung / dashboard (Tài).</summary>
    public static IServiceCollection AddStorefrontModule(this IServiceCollection services, IConfiguration config)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IStorefrontCatalogService, StorefrontCatalogService>();
        services.AddScoped<IHomepageService, HomepageService>();
        services.AddScoped<IShopService, ShopService>();
        services.AddScoped<IContentAdminService, ContentAdminService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IBookDetailService, BookDetailService>();       // UI-04 (Hiệp): trang chi tiết sách
        services.AddScoped<IEbookLibraryService, EbookLibraryService>();   // UI-04 (Hiệp): Tủ ebook + trình đọc
        return services;
    }
}
