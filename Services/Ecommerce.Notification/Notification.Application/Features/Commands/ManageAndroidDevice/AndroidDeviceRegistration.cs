using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Domain.Enums;

namespace Notification.Application.Features.Commands.ManageAndroidDevice;

public sealed class AndroidDeviceRegistration(INotificationDbContext databaseContext)
{
    public static bool IsValid([NotNullWhen(true)] string? installationId) =>
        installationId is { Length: > 0 and <= 256 } &&
        installationId.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    public Task<bool> RegisterAsync(Guid userId, string installationId, CancellationToken cancellationToken) =>
        databaseContext.TryRegisterAndroidDeviceAsync(userId, installationId, cancellationToken);

    public Task UnregisterAsync(Guid userId, string installationId, CancellationToken cancellationToken) =>
        databaseContext.Contacts
            .Where(contact => contact.UserId == userId && contact.Channel == Channel.AndroidPush &&
                contact.Address == installationId)
            .ExecuteDeleteAsync(cancellationToken);
}
