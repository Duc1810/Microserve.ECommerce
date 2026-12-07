using BuildingBlocks.Observability.ApiResponse;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Production.Application.Features.Commands.SearchSynonyms;
using Production.Application.Features.Queries.GetSearchSynonyms;
using Production.Domain.Entities.Catalog;

namespace Production.API.Controllers;

/// <summary>
/// Search rules managed by staff: abbreviations, category wishes, expansions and filler words.
/// Changes apply at the next sync, or right away after POST reload.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/search-synonyms")]
[Authorize(Policy = "ApiScope")]
public class SearchSynonymsController : ControllerBase
{
    private readonly ISender _sender;

    public SearchSynonymsController(ISender sender) => _sender = sender;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] SynonymKind? kind, [FromQuery] bool? active, CancellationToken cancellationToken) =>
        (await _sender.Send(new GetSearchSynonymsQuery(kind, active), cancellationToken)).ToActionResult();

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SearchSynonymRequest request, CancellationToken cancellationToken) =>
        (await _sender.Send(new CreateSearchSynonymCommand(request), cancellationToken)).ToActionResult();

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SearchSynonymRequest request, CancellationToken cancellationToken) =>
        (await _sender.Send(new UpdateSearchSynonymCommand(id, request), cancellationToken)).ToActionResult();

    /// <summary>Switches the rule off; it stays in the table.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken cancellationToken) =>
        (await _sender.Send(new DeactivateSearchSynonymCommand(id), cancellationToken)).ToActionResult();

    [HttpPost("reload")]
    public async Task<IActionResult> Reload(CancellationToken cancellationToken) =>
        (await _sender.Send(new ReloadSearchRulesCommand(), cancellationToken)).ToActionResult();
}
