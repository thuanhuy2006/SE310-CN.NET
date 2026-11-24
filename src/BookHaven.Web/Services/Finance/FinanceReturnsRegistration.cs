using BookHaven.Web.Services.Finance.Returns;

namespace BookHaven.Web.Services.Finance;

public static partial class FinanceServiceCollectionExtensions
{
    // Worker `returns` đăng ký dịch vụ đổi trả / khiếu nại / tranh chấp (BUY-11, SEL-05, ADM-05) tại đây.
    private static void AddFinanceReturns(IServiceCollection services)
    {
        services.AddOptions<ReturnEvidenceOptions>().BindConfiguration(ReturnEvidenceOptions.Section);
        services.AddScoped<IReturnEvidenceStore, ReturnEvidenceStore>();
        services.AddScoped<IReturnService, ReturnService>();
    }
}
