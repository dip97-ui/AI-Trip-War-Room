using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Services;

namespace TripWarRoom.Api.Controllers;

[Route("api/v1/admin/venues")]
[Authorize(Policy = "Admin")]
public sealed class AdminController(IVenueAdminService venueAdmin) : BaseApiController
{
    /// <summary>
    /// Uploads or replaces a destination's venue dataset. Invalid rows are rejected individually with
    /// the exact reason, and nothing invalid is written.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(VenueUploadResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<VenueUploadResponse>> Upload(VenueUploadRequest request, CancellationToken ct) =>
        Ok(await venueAdmin.UploadAsync(request, ct));

    /// <summary>Destinations that currently have a venue dataset loaded.</summary>
    [HttpGet("/api/v1/destinations")]
    public async Task<ActionResult<IReadOnlyList<string>>> Destinations(CancellationToken ct) =>
        Ok(await venueAdmin.DestinationsAsync(ct));
}
