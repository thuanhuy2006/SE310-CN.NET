using System.Security.Cryptography;
using BookHaven.Web.Services.Integration;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookHaven.Web.Services.Ordering;

public static class OrderingServiceCollectionExtensions
{
    /// <summary>Đăng ký module giỏ hàng / checkout / thanh toán / đơn hàng / phí (Quý).</summary>
    public static IServiceCollection AddOrderingModule(this IServiceCollection services, IConfiguration config)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<OrderingOptions>().Bind(config.GetSection(OrderingOptions.Section))
            .Validate(o => o.PaymentTimeout > TimeSpan.Zero && o.ConfirmationTimeout > TimeSpan.Zero && o.ReturnWindow > TimeSpan.Zero, "Ordering: các mốc thời gian phải lớn hơn 0.")
            .ValidateOnStart();
        services.AddOptions<VnPayOptions>().Bind(config.GetSection(VnPayOptions.Section)).PostConfigure<IHostEnvironment>((options, environment) =>
        {
            // Chưa có tài khoản sandbox: Development dùng trang giả lập nội bộ, ký bằng khóa ngẫu nhiên mỗi lần chạy.
            if (environment.IsDevelopment() && string.IsNullOrWhiteSpace(options.TmnCode))
            {
                options.UseSimulator = true;
                options.TmnCode = "DEVSIM01";
                options.HashSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            }
            if (!environment.IsDevelopment()) options.UseSimulator = false;
        });
        services.AddSingleton<VnPayClient>();
        services.AddScoped<FeeService>();
        services.AddScoped<IFeeService>(sp => sp.GetRequiredService<FeeService>());
        services.AddScoped<CartService>();
        services.AddScoped<CheckoutService>();
        services.AddScoped<OrderService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<IOrderStatisticsService, OrderStatisticsService>();

        // Bản giả của module khác. TryAdd: nếu module của Hiệp/Thắng/Thuận đã đăng ký bản thật thì không ghi đè;
        // nếu module đó đăng ký sau thì bản thật thắng (DI lấy đăng ký cuối cùng).
        services.TryAddScoped<INotificationService, FakeNotificationService>();
        services.TryAddScoped<IShippingService, FakeShippingService>();
        services.TryAddScoped<IEbookLicenseService, FakeEbookLicenseService>();
        return services;
    }
}
