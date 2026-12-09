using Notification.Application.Features.Commands.MarkRead;
using Notification.Application.Features.Queries.ListInbox;
using BuildingBlocks.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Notification.API.Controllers;

[ApiController]
[Authorize(Policy = "ApiScope")]
[Route("api/v1/notification/inbox")]
public sealed class InboxController(ICurrentUser currentUser, ListInboxHandler list, MarkReadHandler mark) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAsync(CancellationToken ct, int pageNumber = 1, int pageSize = 20)
    {
        if (string.IsNullOrWhiteSpace(currentUser.UserId)) return Forbid();
        if (pageNumber is < 1 or > 1_000_000 || pageSize is < 1 or > 100) return BadRequest();
        return Ok(await list.HandleAsync(currentUser.UserId, pageNumber, pageSize, ct));
    }

    [HttpPut("{id:int}/read")]
    public async Task<IActionResult> MarkReadAsync(int id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(currentUser.UserId)) return Forbid();
        return await mark.HandleAsync(currentUser.UserId, id, ct) ? NoContent() : NotFound();
    }

    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllReadAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(currentUser.UserId)) return Forbid();
        await mark.HandleAsync(currentUser.UserId, null, ct);
        return NoContent();
    }
}
