using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TripWarRoom.Application.Abstractions;

namespace TripWarRoom.Api.Controllers;

[Route("api/v1/destinations")]
[Authorize]
public sealed class VenuesController(IVenueRepository venues) : BaseApiController
{
    /// <summary>
    /// Destinations that already have a venue dataset, so the client can offer a picker instead of a free-text
    /// field that can silently open a room with an empty board.
    /// </summary>
    [HttpGet("catalogue")]
    public async Task<ActionResult<object>> Catalogue(CancellationToken ct)
    {
        var destinations = await venues.ListDestinationsAsync(ct);
        var payload = new List<object>(destinations.Count);

        foreach (var destination in destinations.OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            payload.Add(new
            {
                destination,
                venueCount = await venues.CountByDestinationAsync(destination, ct)
            });
        }

        return Ok(new { destinations = payload });
    }

    /// <summary>Venue catalogue for a destination, optionally filtered to a radius around an anchor point.</summary>
    [HttpGet("{destination}/venues")]
    public async Task<ActionResult<object>> List(
        string destination,
        [FromQuery] double? nearLat = null,
        [FromQuery] double? nearLng = null,
        [FromQuery] double radiusKm = 2,
        CancellationToken ct = default)
    {
        var catalogue = await venues.ListByDestinationAsync(destination, ct);

        var payload = catalogue
            .Select(v => new
            {
                venueId = v.Id,
                name = v.Name,
                category = v.Category,
                pricePerPerson = v.PricePerPerson,
                dietaryTags = v.DietaryTags,
                hours = new { open = v.HoursOpen.ToString("HH:mm"), close = v.HoursClose.ToString("HH:mm") },
                coordinates = new { lat = v.Lat, lng = v.Lng },
                rating = v.Rating,
                description = v.Description,
                distanceKm = nearLat is null || nearLng is null ? (double?)null : Math.Round(v.DistanceKmTo(nearLat.Value, nearLng.Value), 3)
            })
            .Where(v => v.distanceKm is null || v.distanceKm <= radiusKm)
            .OrderBy(v => v.distanceKm ?? 0)
            .ToList();

        return Ok(new { destination, count = payload.Count, venues = payload });
    }
}
