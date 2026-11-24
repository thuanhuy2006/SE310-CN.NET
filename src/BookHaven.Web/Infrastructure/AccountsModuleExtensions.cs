namespace BookHaven.Web.Infrastructure;

public static class AccountsModuleExtensions
{
    public static IServiceCollection AddAccountsModule(this IServiceCollection services, IConfiguration config)
    {
        // Bước 4: services.AddScoped<IAddressService, AddressService>();
        // Bước 5: services.AddScoped<IShopService, ShopService>();
        return services;
    }
}