namespace BookHaven.Web.Services.Catalog;

public static class CatalogServiceCollectionExtensions
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration _)
    {
        services.AddScoped<ISellerCatalogService, SellerCatalogService>();
        services.AddScoped<ProductModerationService>();   // ADM-02: Admin duyệt / từ chối / gỡ sách
        services.AddSingleton<IBookCoverStore, BookCoverStore>();   // UI-02 (Hiệp): ảnh bìa sách
        return services;
    }
}
