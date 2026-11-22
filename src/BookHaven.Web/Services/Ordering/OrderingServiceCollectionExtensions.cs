using System.Security.Cryptography;
using BookHaven.Web.Services.Integration;

namespace BookHaven.Web.Services.Ordering;

public static class OrderingServiceCollectionExtensions
{
    /// <summary>Đăng ký module giỏ hàng / checkout / thanh toán / đơn hàng / phí (Quý).</summary>
    public static IServiceCollection AddOrdering(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddOptions<OrderingOptions>().Bind(configuration.GetSection(OrderingOptions.Section))
            .Validate(o => o.PaymentTimeout > TimeSpan.Zero && o.ConfirmationTimeout > TimeSpan.Zero && o.ReturnWindow > TimeSpan.Zero, "Ordering: các mốc thời gian phải lớn hơn 0.")
            .ValidateOnStart();
        services.AddOptions<VnPayOptions>().Bind(configuration.GetSection(VnPayOptions.Section)).PostConfigure(options =>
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

        // Bản giả của module khác — đổi sang bản thật khi Hiệp/Thắng/Thuận merge.
        services.AddScoped<INotificationService, FakeNotificationService>();
        services.AddScoped<IShippingService, FakeShippingService>();
        services.AddScoped<IEbookLicenseService, FakeEbookLicenseService>();
        return services;
    }
}
