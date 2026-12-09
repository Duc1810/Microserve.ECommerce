using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net;
using Microsoft.Extensions.Configuration;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;
using Notification.Domain.Enums;

namespace Notification.Infrastructure.Senders;

internal sealed class SmsSender(IHttpClientFactory httpClientFactory, IConfiguration configuration) : INotificationSender
{
    public const string ClientName = "notification-sms";
    public Channel Channel => Channel.Sms;

    public async Task<string?> SendAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(configuration["Delivery:Sms:Endpoint"], UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps)
            throw new PermanentDeliveryException("sms_provider_unconfigured");

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new { to = delivery.Recipient, text = delivery.Body })
        };
        request.Headers.Add("Idempotency-Key", delivery.Id.ToString("D"));
        if (configuration["Delivery:Sms:Token"] is { Length: > 0 } token)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await httpClientFactory.CreateClient(ClientName).SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode && (int)response.StatusCode < 500 &&
            response.StatusCode is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests))
            throw new PermanentDeliveryException("sms_provider_rejected");
        response.EnsureSuccessStatusCode();
        return response.Headers.TryGetValues("X-Message-Id", out var messageIds) ? messageIds.FirstOrDefault() : null;
    }
}
