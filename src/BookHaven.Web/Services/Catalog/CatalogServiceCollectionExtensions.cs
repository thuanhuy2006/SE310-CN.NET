namespace BookHaven.Web.Services.Catalog;

public static class CatalogServiceCollectionExtensions
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration _)
    {
        services.AddScoped<ISellerCatalogService, SellerCatalogService>();
        return services;
    }
}
