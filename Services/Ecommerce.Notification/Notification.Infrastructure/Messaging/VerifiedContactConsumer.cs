using MassTransit;
using Notification.Contracts;
using Notification.Domain.Enums;
using Notification.Infrastructure.Persistence;

namespace Notification.Infrastructure.Messaging;

public sealed class VerifiedContactConsumer(NotificationDbContext databaseContext) :
    IConsumer<VerifiedEmailChanged>,
    IConsumer<VerifiedPhoneChanged>
{
    public async Task Consume(ConsumeContext<VerifiedEmailChanged> context)
    {
        var contact = context.Message;
        if (contact.UserId == Guid.Empty || string.IsNullOrWhiteSpace(contact.Address) || contact.VerifiedAt == default)
        {
            throw new ArgumentException("Invalid verified email.");
        }

        await databaseContext.UpsertVerifiedContactAsync(
            contact.UserId, Channel.Email, contact.Address, contact.VerifiedAt, context.CancellationToken);
    }

    public async Task Consume(ConsumeContext<VerifiedPhoneChanged> context)
    {
        var contact = context.Message;
        if (contact.UserId == Guid.Empty || contact.VerifiedAt == default ||
            contact.Address is not { Length: >= 8 and <= 16 } || contact.Address[0] != '+' ||
            contact.Address[1] == '0' || contact.Address.Skip(1).Any(character => !char.IsAsciiDigit(character)))
        {
            throw new ArgumentException("Invalid verified phone number. Expected E.164.");
        }

        await databaseContext.UpsertVerifiedContactAsync(
            contact.UserId, Channel.Sms, contact.Address, contact.VerifiedAt, context.CancellationToken);
    }
}
