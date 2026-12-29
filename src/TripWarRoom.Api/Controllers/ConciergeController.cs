using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Services;

namespace TripWarRoom.Api.Controllers;

[Route("api/v1/trips/{tripId:guid}/ai")]
[Authorize]
public sealed class ConciergeController(IConciergeService concierge) : BaseApiController
{
    /// <summary>
    /// Asks the concierge a constraint-bound question. The reply only ever cites venues from the
    /// loaded dataset that pass every active budget, dietary, hours and proximity rule.
    /// </summary>
    [HttpPost("ask")]
    [ProducesResponseType(typeof(AskConciergeResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AskConciergeResponse>> Ask(Guid tripId, AskConciergeRequest request, CancellationToken ct) =>
        Ok(await concierge.AskAsync(tripId, CurrentUserId, request, ct));
}
