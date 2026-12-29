using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Services;

namespace TripWarRoom.Api.Controllers;

[Route("api/v1/dashboard")]
[Authorize]
public sealed class DashboardController(
    IAnalyticsService analytics,
    IRecommendationService recommendations) : BaseApiController
{
    /// <summary>Profile, active trips, past-session analytics and the recommendation rail.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardResponse>> Get(CancellationToken ct) =>
        Ok(await analytics.DashboardAsync(CurrentUserId, ct));

    [HttpGet("recommendations")]
    public async Task<ActionResult<IReadOnlyList<RecommendationResponse>>> Recommendations(
        [FromQuery] string destination, [FromQuery] int take = 5, CancellationToken ct = default) =>
        Ok(await recommendations.RecommendAsync(CurrentUserId, destination, take, ct));
}
