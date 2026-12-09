using Notification.Application.Commons;
using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Application.Features.Commands.AcceptNotification;

public sealed class DeliveryContext(NotificationRequested request, NotificationTypeDefinition definition, Channel channel)
{
    public NotificationRequested Request { get; } = request;
    public NotificationTypeDefinition Definition { get; } = definition;
    public Channel Channel { get; } = channel;
    public string? Recipient { get; set; }
    public (string Subject, string Body)? Content { get; set; }
}
