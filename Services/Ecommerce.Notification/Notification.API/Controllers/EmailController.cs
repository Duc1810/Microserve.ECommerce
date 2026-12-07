using BuildingBlocks.Observability.ApiResponse;
using Microsoft.AspNetCore.Mvc;
using Notification.API.Email;

namespace Notification.API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/[controller]")]
[ApiVersion("1.0")]
public class EmailController(EmailQueue queue) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Send([FromBody] EmailRequestDTO request, CancellationToken ct)
    {
        var key = Request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(key))
            key = Guid.NewGuid().ToString();
        if (!await queue.EnqueueAsync(EmailQueue.Key("http", key), request, ct))
            return Conflict();

        return Ok(ApiResponse<object>.Ok("Email queued"));
    }
}
