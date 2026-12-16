using BookHaven.Web.Services.Integration;

namespace BookHaven.Web.Services.Catalog;

public static class CatalogServiceCollectionExtensions
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration _)
    {
        services.AddScoped<ISellerCatalogService, SellerCatalogService>();
        services.AddScoped<ProductModerationService>();   // ADM-02: Admin duyệt / từ chối / gỡ sách
        services.AddSingleton<IBookCoverStore, BookCoverStore>();   // UI-02 (Hiệp): ảnh bìa sách
        services.AddSingleton<IEbookFileStore, EbookFileStore>();   // SEL-11: tệp PDF ebook & giấy tờ phân phối
        services.AddScoped<IEbookLicenseService, EbookLicenseService>();   // BUY-18: cấp/thu hồi quyền đọc & tải ebook
        return services;
    }
}
