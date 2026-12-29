using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Services;

namespace TripWarRoom.Api.Controllers;

[Route("api/v1/trips/{tripId:guid}")]
[Authorize]
public sealed class BoardController(
    IBoardService board,
    IVoteService votes,
    IChatService chat,
    IAnalyticsService analytics) : BaseApiController
{
    /// <summary>Full board state: items, budget, open conflicts, votes and who is connected right now.</summary>
    [HttpGet("board")]
    public async Task<ActionResult<BoardSnapshotResponse>> Snapshot(Guid tripId, CancellationToken ct) =>
        Ok(await board.GetSnapshotAsync(tripId, CurrentUserId, ct));

    [HttpPost("items")]
    [Authorize(Policy = "Planner")]
    [ProducesResponseType(typeof(ItineraryItemResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<ItineraryItemResponse>> Pin(Guid tripId, PinItemRequest request, CancellationToken ct) =>
        Created(string.Empty, await board.PinAsync(tripId, CurrentUserId, request, ct));

    /// <summary>Moves an item. Send the positionVersion you last saw; a stale value returns 409 with the current version.</summary>
    [HttpPatch("items/{itemId:guid}")]
    [Authorize(Policy = "Planner")]
    public async Task<ActionResult<ItineraryItemResponse>> Move(Guid tripId, Guid itemId, MoveItemRequest request, CancellationToken ct) =>
        Ok(await board.MoveAsync(tripId, CurrentUserId, itemId, request, ct));

    [HttpPost("items/{itemId:guid}/lock")]
    [Authorize(Policy = "Leader")]
    public async Task<ActionResult<ItineraryItemResponse>> Lock(Guid tripId, Guid itemId, CancellationToken ct) =>
        Ok(await board.LockAsync(tripId, CurrentUserId, itemId, ct));

    [HttpPost("items/{itemId:guid}/unlock")]
    [Authorize(Policy = "Leader")]
    public async Task<ActionResult<ItineraryItemResponse>> Unlock(Guid tripId, Guid itemId, CancellationToken ct) =>
        Ok(await board.UnlockAsync(tripId, CurrentUserId, itemId, ct));

    [HttpDelete("items/{itemId:guid}")]
    [Authorize(Policy = "Planner")]
    public async Task<IActionResult> Remove(Guid tripId, Guid itemId, CancellationToken ct)
    {
        await board.RemoveAsync(tripId, CurrentUserId, itemId, ct);
        return NoContent();
    }

    /// <summary>Budget split. mode=weighted weights each traveller by their declared ceiling.</summary>
    [HttpGet("budget")]
    public async Task<ActionResult<BudgetSummaryResponse>> Budget(Guid tripId, [FromQuery] string mode = "even", CancellationToken ct = default) =>
        Ok(await board.GetBudgetAsync(tripId, CurrentUserId,
            mode.Equals("weighted", StringComparison.OrdinalIgnoreCase) ? BudgetSplitMode.Weighted : BudgetSplitMode.Even, ct));

    [HttpGet("chat")]
    public async Task<ActionResult<IReadOnlyList<ChatMessageResponse>>> Chat(Guid tripId, [FromQuery] int limit = 100, CancellationToken ct = default) =>
        Ok(await chat.HistoryAsync(tripId, CurrentUserId, limit, ct));

    [HttpPost("chat")]
    public async Task<ActionResult<ChatMessageResponse>> Post(Guid tripId, [FromBody] string body, CancellationToken ct) =>
        Ok(await chat.PostAsync(tripId, CurrentUserId, body, ct));

    [HttpPost("votes")]
    [Authorize(Policy = "Planner")]
    [ProducesResponseType(typeof(VoteResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<VoteResponse>> OpenVote(Guid tripId, OpenVoteRequest request, CancellationToken ct) =>
        Created(string.Empty, await votes.OpenAsync(tripId, CurrentUserId, request, ct));

    [HttpPost("votes/{voteId:guid}/ballot")]
    public async Task<ActionResult<VoteResponse>> Cast(Guid tripId, Guid voteId, CastVoteRequest request, CancellationToken ct) =>
        Ok(await votes.CastAsync(tripId, CurrentUserId, voteId, request, ct));

    /// <summary>Resolves a vote. Before the closing time only the Trip Leader may do this.</summary>
    [HttpPost("votes/{voteId:guid}/resolve")]
    public async Task<ActionResult<VoteResponse>> Resolve(Guid tripId, Guid voteId, CancellationToken ct) =>
        Ok(await votes.ResolveAsync(tripId, CurrentUserId, voteId, ct));

    /// <summary>Session analytics: planning duration, peak concurrency, concierge usage, conflicts, final split.</summary>
    [HttpGet("analytics")]
    public async Task<ActionResult<SessionAnalyticsResponse>> Analytics(Guid tripId, CancellationToken ct) =>
        Ok(await analytics.SessionAsync(tripId, CurrentUserId, ct));
}
