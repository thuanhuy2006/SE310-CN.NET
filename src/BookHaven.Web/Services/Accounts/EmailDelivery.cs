using System.Threading.Channels;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace BookHaven.Web.Services.Accounts;

/// <summary>
/// Cấu hình SMTP (mục "Email"). Mặc định gửi tới smtp4dev trên máy: localhost:2525, không mã hóa, không đăng nhập.
/// Đổi sang Gmail: đặt bằng user-secrets, KHÔNG ghi mật khẩu vào appsettings:
///   Email:Host=smtp.gmail.com  Email:Port=587  Email:Security=StartTls
///   Email:UserName=&lt;gmail&gt;  Email:Password=&lt;app password 16 ký tự&gt;  Email:FromAddress=&lt;gmail&gt;
/// </summary>
public class EmailOptions
{
    public const string Section = "Email";

    /// <summary>false: không gửi email (chỉ ghi log), thông báo web vẫn chạy.</summary>
    public bool Enabled { get; set; } = true;
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 2525;
    /// <summary>None | StartTls | SslOnConnect | Auto</summary>
    public string Security { get; set; } = "None";
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@bookhaven.local";
    public string FromName { get; set; } = "BookHaven";
    /// <summary>Địa chỉ gốc của web để tạo link tuyệt đối trong email.</summary>
    public string AppBaseUrl { get; set; } = "http://localhost:5100";
}

public record EmailMessage(string ToAddress, string ToName, string Subject, string HtmlBody, string TextBody);

/// <summary>Hàng đợi email: nơi gọi chỉ xếp thư rồi đi tiếp, không phải chờ máy chủ SMTP.</summary>
public interface IEmailOutbox
{
    void Enqueue(EmailMessage message);
}

public class ChannelEmailOutbox : IEmailOutbox
{
    private readonly Channel<EmailMessage> channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest });

    public ChannelReader<EmailMessage> Reader => channel.Reader;

    public void Enqueue(EmailMessage message) => channel.Writer.TryWrite(message);
}

public interface IEmailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

/// <summary>Gửi email qua SMTP bằng MailKit (theo requirement).</summary>
public class SmtpEmailTransport(IOptions<EmailOptions> options) : IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var o = options.Value;
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName, message.ToAddress));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

        var security = Enum.TryParse<SecureSocketOptions>(o.Security, ignoreCase: true, out var parsed) ? parsed : SecureSocketOptions.Auto;
        using var client = new SmtpClient { Timeout = 15_000 };
        await client.ConnectAsync(o.Host, o.Port, security, ct);
        if (!string.IsNullOrEmpty(o.UserName))
            await client.AuthenticateAsync(o.UserName, o.Password ?? "", ct);
        // MailKit 5: gửi qua đối tượng yêu cầu SmtpSendRequest (không còn SendAsync(MimeMessage, CancellationToken))
        await client.SendAsync(new SmtpSendRequest(mime), ct);
        await client.DisconnectAsync(quit: true, ct);
    }
}

/// <summary>Tiến trình nền lấy thư trong hàng đợi và gửi. Lỗi gửi chỉ ghi log, không ảnh hưởng đơn hàng.</summary>
public class EmailDispatchWorker(ChannelEmailOutbox outbox, IEmailTransport transport, IOptions<EmailOptions> options,
    ILogger<EmailDispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in outbox.Reader.ReadAllAsync(stoppingToken))
        {
            if (!options.Value.Enabled)
            {
                logger.LogInformation("Email đang tắt (Email:Enabled=false), bỏ qua thư \"{Subject}\" tới {To}", message.Subject, message.ToAddress);
                continue;
            }
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    await transport.SendAsync(message, stoppingToken);
                    logger.LogInformation("Đã gửi email \"{Subject}\" tới {To}", message.Subject, message.ToAddress);
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    if (attempt == 2)
                        logger.LogError(ex, "Gửi email \"{Subject}\" tới {To} thất bại (máy chủ {Host}:{Port})",
                            message.Subject, message.ToAddress, options.Value.Host, options.Value.Port);
                    else
                        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                }
            }
        }
    }
}
