using BookHaven.Web.Services.Accounts;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookHaven.Web.Infrastructure;

public static class AccountsModuleExtensions
{
    public static IServiceCollection AddAccountsModule(this IServiceCollection services, IConfiguration config)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ShopDocumentStore>();      // SEL-01
        services.AddScoped<ShopProfileService>();        // SEL-01 + ADM-01
        services.AddScoped<IAddressService, AddressService>();   // BUY-09
        // Bước 5: thông báo
        return services;
    }
}