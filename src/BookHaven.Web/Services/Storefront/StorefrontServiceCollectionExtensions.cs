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
        services.AddScoped<IBannerImageStore, BannerImageStore>();
        services.AddScoped<IContentAdminService, ContentAdminService>();
        services.AddScoped<IDashboardService, DashboardService>();
        return services;
    }
}
