using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using Notification.Data;

namespace Notification.API.Email;

public interface IEmailTransport
{
    Task SendAsync(EmailDelivery row, CancellationToken ct);
}

public sealed class SmtpEmailTransport(IOptions<EmailSetting> options) : IEmailTransport
{
    public async Task SendAsync(EmailDelivery row, CancellationToken ct)
    {
        var settings = options.Value;
        using var message = new MailMessage
        {
            From = new MailAddress(settings.Email, settings.DisplayName),
            Subject = row.Subject,
            Body = row.Body,
            IsBodyHtml = true,
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8
        };
        message.To.Add(new MailAddress(row.Recipient));
        message.Headers.Add("Message-ID", $"<{row.Id}@notification.local>");
        using var smtp = new SmtpClient(settings.Host, settings.Port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(settings.Email, settings.Password)
        };
        await smtp.SendMailAsync(message, ct);
    }
}
