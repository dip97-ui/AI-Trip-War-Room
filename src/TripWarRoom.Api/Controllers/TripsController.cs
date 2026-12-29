using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Services;

namespace TripWarRoom.Api.Controllers;

[Route("api/v1/trips")]
[Authorize]
public sealed class TripsController(ITripService trips) : BaseApiController
{
    /// <summary>Creates a Trip Room. The caller becomes its Leader.</summary>
    [HttpPost]
    [Authorize(Policy = "Planner")]
    [ProducesResponseType(typeof(TripResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<TripResponse>> Create(CreateTripRequest request, CancellationToken ct) =>
        Created(string.Empty, await trips.CreateAsync(CurrentUserId, request, ct));

    [HttpPost("join")]
    public async Task<ActionResult<TripResponse>> Join(JoinTripRequest request, CancellationToken ct) =>
        Ok(await trips.JoinAsync(CurrentUserId, request, ct));

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TripResponse>>> Mine(CancellationToken ct) =>
        Ok(await trips.ListMineAsync(CurrentUserId, ct));

    [HttpGet("{tripId:guid}")]
    public async Task<ActionResult<TripResponse>> Get(Guid tripId, CancellationToken ct) =>
        Ok(await trips.GetAsync(tripId, CurrentUserId, ct));

    /// <summary>Leader-only: change whether a co-traveller may pin items or only watch.</summary>
    [HttpPatch("{tripId:guid}/participants/{userId:guid}/role")]
    [Authorize(Policy = "Leader")]
    public async Task<ActionResult<TripResponse>> ChangeRole(Guid tripId, Guid userId, ChangeParticipantRoleRequest request, CancellationToken ct) =>
        Ok(await trips.ChangeParticipantRoleAsync(tripId, CurrentUserId, userId, request.Role, ct));

    [HttpDelete("{tripId:guid}/participants/{userId:guid}")]
    [Authorize(Policy = "Leader")]
    public async Task<ActionResult<TripResponse>> Remove(Guid tripId, Guid userId, CancellationToken ct) =>
        Ok(await trips.RemoveParticipantAsync(tripId, CurrentUserId, userId, ct));

    [HttpPost("{tripId:guid}/leader")]
    [Authorize(Policy = "Leader")]
    public async Task<ActionResult<TripResponse>> TransferLeadership(Guid tripId, TransferLeadershipRequest request, CancellationToken ct) =>
        Ok(await trips.TransferLeadershipAsync(tripId, CurrentUserId, request.NewLeaderUserId, ct));
}
