using BookHaven.Web.Services.Integration;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookHaven.Web.Services.Finance;

public static partial class FinanceServiceCollectionExtensions
{
    /// <summary>Đăng ký module vận chuyển, đổi trả, tranh chấp, ví & chi trả (Thuận).</summary>
    public static IServiceCollection AddFulfillmentModule(this IServiceCollection services, IConfiguration config)
    {
        // Thay thế FakeShippingService của Quý bằng ShippingService thật mà không sửa code của Quý.
        services.Replace(ServiceDescriptor.Scoped<IShippingService, ShippingService>());
        services.AddScoped<IShipmentService, ShipmentService>();
        services.AddScoped<IWalletService, WalletService>();

        AddFinanceOrders(services);
        AddFinanceReturns(services);
        AddFinanceWallet(services);
        return services;
    }
}
