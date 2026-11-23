using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Finance.Orders;

/// <summary>BackgroundService chạy định kỳ các job tự hủy (15p/48h) và tự hoàn tất đơn (BR-02, BR-03, BR-08).</summary>
public class OrderAutomationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<OrderJobsOptions> options,
    ILogger<OrderAutomationBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var cfg = options.Value;
        if (!cfg.Enabled)
        {
            logger.LogInformation("OrderAutomationBackgroundService đang tắt theo cấu hình.");
            return;
        }

        var interval = cfg.PollInterval > TimeSpan.Zero ? cfg.PollInterval : TimeSpan.FromMinutes(1);
        logger.LogInformation("OrderAutomationBackgroundService khởi động với chu kỳ {Interval}.", interval);

        using var timer = new PeriodicTimer(interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                    break;

                await using var scope = scopeFactory.CreateAsyncScope();
                var automation = scope.ServiceProvider.GetRequiredService<IOrderAutomationService>();
                await automation.RunAllAsync("Tự động (BackgroundService)", stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi không mong muốn trong vòng lặp OrderAutomationBackgroundService.");
            }
        }
    }
}
