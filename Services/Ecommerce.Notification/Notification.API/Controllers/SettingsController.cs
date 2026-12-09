using Notification.Application.Features.Commands.UpdateSetting;
using Notification.Application.Features.Queries.GetSettings;
using BuildingBlocks.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Notification.Domain.Enums;

namespace Notification.API.Controllers;

[ApiController]
[Authorize(Policy = "ApiScope")]
[Route("api/v1/notification/settings")]
public sealed class SettingsController(
    ICurrentUser currentUser,
    GetSettingsHandler settings,
    UpdateSettingHandler update) : ControllerBase
{
    public sealed record Preference(bool? OptIn);
    public sealed record PreferenceResponse(string Category, string Channel, bool OptIn, DateTimeOffset? UpdatedAt);

    [HttpGet]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentUser.UserId, out var userId) || userId == Guid.Empty)
        {
            return Forbid();
        }

        var result = await settings.HandleAsync(userId, cancellationToken);
        return Ok(result.Select(s => new PreferenceResponse(s.Category.ToString(),
            s.Channel.ToString(), s.OptIn, s.UpdatedAt)));
    }

    [HttpPut("{category}/{channel}")]
    public async Task<IActionResult> PutAsync(string category, string channel, Preference preference, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentUser.UserId, out var userId) || userId == Guid.Empty)
        {
            return Forbid();
        }

        if (!category.Equals(nameof(NotificationCategory.Marketing), StringComparison.OrdinalIgnoreCase) ||
            !Enum.TryParse<Channel>(channel, true, out var selectedChannel) ||
            !channel.Equals(selectedChannel.ToString(), StringComparison.OrdinalIgnoreCase) || preference.OptIn is not bool optIn)
        {
            return BadRequest("Expected Marketing, a valid channel and an optIn value.");
        }

        await update.HandleAsync(userId, selectedChannel, optIn, cancellationToken);
        return NoContent();
    }
}
