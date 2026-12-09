using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;

namespace Notification.API.Hubs;

[Authorize(Policy = "ApiScope")]
public class NotificationHub : Hub
{
}

public class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User?.FindFirst("sub")?.Value
        ?? connection.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
}

public sealed class SignalRInboxPusher(IHubContext<NotificationHub> hub) : IInboxPusher
{
    public Task PushAsync(InboxMessage message, CancellationToken cancellationToken) =>
        hub.Clients.User(message.UserId).SendAsync("notification:created", message, cancellationToken);
}
