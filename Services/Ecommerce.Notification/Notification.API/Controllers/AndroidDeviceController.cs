using Notification.Application.Features.Commands.ManageAndroidDevice;
using BuildingBlocks.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Notification.API.Controllers;

[ApiController]
[Authorize(Policy = "ApiScope")]
[Route("api/v1/notification/android-device")]
public sealed class AndroidDeviceController(
    ICurrentUser currentUser,
    AndroidDeviceRegistration devices) : ControllerBase
{
    public sealed record Registration(string? InstallationId);

    [HttpPut]
    public async Task<IActionResult> RegisterAsync(Registration registration, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentUser.UserId, out var userId) || userId == Guid.Empty)
        {
            return Forbid();
        }

        var installationId = registration.InstallationId;
        if (!AndroidDeviceRegistration.IsValid(installationId))
        {
            return BadRequest("Invalid Firebase installation ID.");
        }

        return await devices.RegisterAsync(userId, installationId, cancellationToken) ? NoContent() : Conflict("The installation is already registered.");
    }

    [HttpDelete]
    public async Task<IActionResult> UnregisterAsync([FromBody] Registration registration, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentUser.UserId, out var userId) || userId == Guid.Empty)
        {
            return Forbid();
        }

        var installationId = registration.InstallationId;
        if (!AndroidDeviceRegistration.IsValid(installationId))
        {
            return BadRequest("Invalid Firebase installation ID.");
        }

        await devices.UnregisterAsync(userId, installationId, cancellationToken);
        return NoContent();
    }
}
