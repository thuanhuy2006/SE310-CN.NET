using BookHaven.Web.Services.Accounts;
using BookHaven.Web.Services.Integration;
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
        // BUY-13: thông báo web + email. Đăng ký trước AddOrderingModule, nên bản giả (TryAdd) của Quý không được dùng.
        services.AddOptions<EmailOptions>().Bind(config.GetSection(EmailOptions.Section));
        services.AddSingleton<ChannelEmailOutbox>();
        services.AddSingleton<IEmailOutbox>(sp => sp.GetRequiredService<ChannelEmailOutbox>());
        services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
        services.AddHostedService<EmailDispatchWorker>();
        services.AddScoped<NotificationCenter>();
        services.AddScoped<INotificationService, NotificationService>();
        return services;
    }
}