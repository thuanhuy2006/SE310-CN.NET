using BookHaven.Web.Services.Finance.Orders;

namespace BookHaven.Web.Services.Finance;

public static partial class FinanceServiceCollectionExtensions
{
    // Worker `orders` đăng ký dịch vụ xử lý đơn (SEL-04) và BackgroundService tại đây.
    private static void AddFinanceOrders(IServiceCollection services)
    {
        services.AddOptions<OrderJobsOptions>()
            .BindConfiguration(OrderJobsOptions.Section);
        services.AddSingleton<OrderAutomationStatusStore>();
        services.AddScoped<ISellerOrderProcessingService, SellerOrderProcessingService>();
        services.AddScoped<IOrderAutomationService, OrderAutomationService>();
        services.AddHostedService<OrderAutomationBackgroundService>();
    }
}
