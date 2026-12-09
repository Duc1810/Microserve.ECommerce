using FirebaseAdmin.Messaging;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;
using Notification.Domain.Enums;
using Notification.Infrastructure.Persistence;

namespace Notification.Infrastructure.Senders;

internal sealed class AndroidPushSender(NotificationDbContext databaseContext, Lazy<FirebaseMessaging> messaging) : INotificationSender
{
    public Channel Channel => Channel.AndroidPush;

    public static FirebaseMessaging CreateClient(IConfiguration configuration)
    {
        var project = configuration["Delivery:Firebase:ProjectId"];
        if (string.IsNullOrWhiteSpace(project))
            throw new PermanentDeliveryException("firebase_provider_unconfigured");
        var app = FirebaseApp.Create(new AppOptions
        {
            ProjectId = project,
            Credential = GoogleCredential.GetApplicationDefault()
        }, "notification-android");
        return FirebaseMessaging.GetMessaging(app);
    }

    public async Task<string?> SendAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            return await messaging.Value.SendAsync(new Message
            {
                Fid = delivery.Recipient,
                Notification = new FirebaseAdmin.Messaging.Notification { Title = delivery.Subject, Body = delivery.Body },
                Data = new Dictionary<string, string> { ["notificationId"] = delivery.NotificationId.ToString("D") }
            }, cancellationToken);
        }
        catch (FirebaseMessagingException exception) when (exception.MessagingErrorCode == MessagingErrorCode.Unregistered)
        {
            var owners = databaseContext.Notifications.Where(n => n.Id == delivery.NotificationId).Select(n => n.UserId);
            await databaseContext.Contacts.Where(c => owners.Contains(c.UserId) && c.Channel == Channel.AndroidPush &&
                c.Address == delivery.Recipient && c.VerifiedAt <= delivery.LastAttemptAt).ExecuteDeleteAsync(cancellationToken);
            throw new DeliverySuppressedException("android_registration_expired");
        }
        catch (FirebaseMessagingException exception) when (exception.MessagingErrorCode is MessagingErrorCode.InvalidArgument or MessagingErrorCode.SenderIdMismatch)
        {
            throw new PermanentDeliveryException("firebase_provider_rejected");
        }
    }
}
