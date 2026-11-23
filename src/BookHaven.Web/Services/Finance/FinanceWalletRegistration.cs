using BookHaven.Web.Services.Finance.Wallet;

namespace BookHaven.Web.Services.Finance;

public static partial class FinanceServiceCollectionExtensions
{
    // Worker `wallet` đăng ký dịch vụ truy vấn tài chính / yêu cầu rút tiền / chi trả (SEL-06, ADM-07) tại đây.
    private static void AddFinanceWallet(IServiceCollection services)
    {
        services.AddScoped<ISellerFinanceService, SellerFinanceService>();
        services.AddScoped<IAdminPayoutService, AdminPayoutService>();
    }
}
