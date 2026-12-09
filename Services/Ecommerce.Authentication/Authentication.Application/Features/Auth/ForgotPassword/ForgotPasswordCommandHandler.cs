using System.Text.Json;
using System.Web;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Notification.Contracts;

namespace Authentication.Application.Features.Auth.ForgotPassword;

public sealed class ForgotPasswordCommandHandler(
    UserManager<User> users, ILogger<ForgotPasswordCommandHandler> logger, IConfiguration config,
    ISendEndpointProvider outbox, DbContext db) : ICommandHandler<ForgotPasswordCommand, Result<ForgotPasswordResult>>
{
    public async Task<Result<ForgotPasswordResult>> Handle(ForgotPasswordCommand request, CancellationToken ct)
    {
        try
        {
            var user = await users.FindByEmailAsync(request.Email.ToString());
            if (user == null || !user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email) ||
                !Guid.TryParse(user.Id, out var userId))
                return Result<ForgotPasswordResult>.ResponseSuccess(new ForgotPasswordResult(true));

            var token = await users.GeneratePasswordResetTokenAsync(user);
            var baseUrl = config["Auth:ResetPasswordUrl"] ?? "http://localhost:5151/reset-password";
            var resetUrl = $"{baseUrl}?token={HttpUtility.UrlEncode(token)}&email={Uri.EscapeDataString(user.Email)}";
            var id = Guid.NewGuid();
            const string type = "auth.password-reset";
            var notification = new NotificationRequested(id, type, userId, $"password-reset:{id:D}",
                System.Diagnostics.Activity.Current?.TraceId.ToString(), DateTimeOffset.UtcNow, new()
                {
                    ["expectedEmail"] = JsonSerializer.SerializeToElement(user.Email),
                    ["resetUrl"] = JsonSerializer.SerializeToElement(resetUrl)
                });
            var endpoint = await outbox.GetSendEndpoint(new Uri($"queue:{NotificationQueues.Critical}"));
            await endpoint.Send(notification, ct);
            await db.SaveChangesAsync(ct);
            return Result<ForgotPasswordResult>.ResponseSuccess(new ForgotPasswordResult(true));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError("Could not enqueue the password reset notification: {ErrorType}", ex.GetType().Name);
            return Result<ForgotPasswordResult>.ResponseError(ErrorCodes.InternalError, ErrorMessages.InternalServerError,
                HttpStatusCode.InternalServerError);
        }
    }
}
