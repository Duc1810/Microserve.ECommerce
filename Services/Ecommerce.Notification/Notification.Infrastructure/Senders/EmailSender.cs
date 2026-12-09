using System.Net.Mail;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;
using Notification.Domain.Enums;

namespace Notification.Infrastructure.Senders;

public sealed class EmailSetting
{
    public string Email { get; set; } = default!;
    public string Password { get; set; } = default!;
    public string Host { get; set; } = default!;
    public string DisplayName { get; set; } = "Ecommerce";
    public int Port { get; set; } = 587;
}

internal sealed class EmailSender(IOptions<EmailSetting> options) : INotificationSender
{
    public Channel Channel => Channel.Email;

    public async Task<string?> SendAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        if (!MailAddress.TryCreate(delivery.Recipient, out var recipientAddress) ||
            recipientAddress.Address != delivery.Recipient)
        {
            throw new PermanentDeliveryException("invalid_email_address");
        }

        var settings = options.Value;
        using var message = new MailMessage
        {
            From = new MailAddress(settings.Email, settings.DisplayName),
            Subject = delivery.Subject!,
            Body = delivery.Body!,
            IsBodyHtml = true,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8
        };
        message.To.Add(recipientAddress);
        message.Headers.Add("Message-ID", $"<{delivery.Id:D}@notification.local>");

        using var smtpClient = new SmtpClient(settings.Host, settings.Port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(settings.Email, settings.Password)
        };
        await smtpClient.SendMailAsync(message, cancellationToken);
        return null; // SmtpClient does not expose the server's message ID.
    }
}
