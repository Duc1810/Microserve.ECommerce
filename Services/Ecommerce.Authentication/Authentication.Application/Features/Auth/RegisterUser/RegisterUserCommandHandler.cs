
using Authentication.Domain.Enums;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Notification.Contracts;


using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;


namespace Authentication.Application.Features.Auth.RegisterUser;

public class RegisterUserCommandHandler : ICommandHandler<RegisterUserCommand, Result<RegisterUserResult>>
{
    private readonly UserManager<User> _userManager;
    private readonly ILogger<RegisterUserCommandHandler> _logger;
    private readonly ISendEndpointProvider _outbox;
    private readonly DbContext _db;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly string FrontendHref = "http://localhost:5151";

    public RegisterUserCommandHandler(
        UserManager<User> userManager,
        ILogger<RegisterUserCommandHandler> logger,
        ISendEndpointProvider outbox, DbContext db,
        IDataProtectionProvider dataProtection)
    {
        _userManager = userManager;
        _logger = logger;
        _outbox = outbox;
        _db = db;
        _dataProtection = dataProtection;
    }

    public async Task<Result<RegisterUserResult>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        try
        {

            var logContext = new { User = request.PayLoad.UserName, Email = request.PayLoad.Email };
            var payLoad = request.PayLoad;
            var normalizedEmail = payLoad.Email.Trim();
            var normalizedUser = payLoad.UserName.Trim();

            if (await _userManager.FindByEmailAsync(normalizedEmail) is not null)
            {
                _logger.LogWarning($"[{nameof(Handle)}] email_exists {logContext}");
                return Result<RegisterUserResult>.ResponseError(CodeStatus.EmailAlreadyExists, ErrorMessages.EmailAlreadyExists, HttpStatusCode.BadRequest);
            }

            if (await _userManager.FindByNameAsync(normalizedUser) is not null)
            {
                _logger.LogWarning($"[{nameof(Handle)}] username_exists {logContext}");
                return Result<RegisterUserResult>.ResponseError(CodeStatus.UsernameAlreadyExists, ErrorMessages.UsernameAlreadyExists, HttpStatusCode.BadRequest);
            }

            var user = new User
            {
                UserName = payLoad.UserName,
                Email = payLoad.Email,
                EmailConfirmed = false
            };

            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            var createUser = await _userManager.CreateAsync(user, payLoad.Password);

            if (!createUser.Succeeded)
            {
                var errors = string.Join(", ", createUser.Errors.Select(e => e.Description));
                _logger.LogError($"[{nameof(Handle)}] create_failed {errors} {logContext}");

                return Result<RegisterUserResult>.ResponseError(CodeStatus.UserCreationFailed, $"{ErrorMessages.UserCreationFailed}: {errors}", HttpStatusCode.BadRequest, createUser.Errors);
            }

            var role = await _userManager.AddToRoleAsync(user, nameof(AuthRole.User));
            if (!role.Succeeded) throw new InvalidOperationException("Could not assign the default role.");

            var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);

            var confirmLink = await BuildConfirmLinkAsync(user, TimeSpan.FromHours(24), FrontendHref, token);

            var userId = Guid.Parse(user.Id);
            var key = $"registration-confirmation:{userId:D}";
            var id = new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));
            const string type = "auth.registration-confirmation";
            var endpoint = await _outbox.GetSendEndpoint(new Uri($"queue:{NotificationQueues.Critical}"));
            await endpoint.Send(new NotificationRequested(id, type, userId, key, null, DateTimeOffset.UtcNow,
                new()
                {
                    ["expectedEmail"] = JsonSerializer.SerializeToElement(normalizedEmail),
                    ["confirmUrl"] = JsonSerializer.SerializeToElement(confirmLink)
                }), cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation($"[{nameof(Handle)}] success {logContext}");
            return Result<RegisterUserResult>.ResponseSuccess(new RegisterUserResult(Message: "User register successfully"));

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"[{nameof(Handle)}] unexpected_error");
            return Result<RegisterUserResult>.ResponseError(
                code: ErrorCodes.InternalError,
                message: ErrorMessages.InternalServerError,
                status: HttpStatusCode.InternalServerError
            );
        }
    }

    private async Task<string> BuildConfirmLinkAsync(User user, TimeSpan lifetime, string frontEndBaseUrl, string token)
    {
        var payload = new EmailConfirmPayload(user.Id, user.Email!, token);
        var json = JsonSerializer.Serialize(payload);

        var protector = _dataProtection.CreateProtector("confirm-email:v1");
        var timeProtector = protector.ToTimeLimitedDataProtector();
        var protectedPayload = timeProtector.Protect(json, lifetime);

        var tokenEncoded = WebUtility.UrlEncode(protectedPayload);
        return $"{frontEndBaseUrl}/verify?token={tokenEncoded}";
    }
}
