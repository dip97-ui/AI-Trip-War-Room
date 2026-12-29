using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Infrastructure.Persistence;

namespace TripWarRoom.Infrastructure.Seed;

/// <summary>
/// Loads the authored destination dataset that ships with the repository. Idempotent: a destination
/// that already has venues is left untouched, so restarting the API never duplicates the catalogue.
/// </summary>
public static class VenueDatasetSeeder
{
    private const string ResourceName = "TripWarRoom.Infrastructure.Seed.Data.lisbon-venues.json";

    public static async Task<int> SeedAsync(TripWarRoomDbContext db, ILogger? logger = null, CancellationToken ct = default)
    {
        var payload = ReadEmbeddedDataset();
        if (payload is null)
        {
            logger?.LogWarning("No embedded venue dataset found; starting with an empty catalogue.");
            return 0;
        }

        var destination = payload.Destination;
        var alreadyLoaded = await db.Venues.AnyAsync(v => v.Destination == destination, ct);
        if (alreadyLoaded)
        {
            logger?.LogInformation("Venue catalogue for {Destination} already loaded; skipping seed.", destination);
            return 0;
        }

        var venues = new List<Venue>(payload.Venues.Count);
        foreach (var row in payload.Venues)
        {
            venues.Add(new Venue(
                Guid.NewGuid(),
                destination,
                row.Name,
                row.Category,
                row.PricePerPerson,
                row.DietaryTags ?? [],
                TimeOnly.ParseExact(row.HoursOpen, ["HH:mm", "H:mm"], CultureInfo.InvariantCulture),
                TimeOnly.ParseExact(row.HoursClose, ["HH:mm", "H:mm"], CultureInfo.InvariantCulture),
                row.Lat,
                row.Lng,
                row.Description ?? string.Empty,
                row.Rating));
        }

        await db.Venues.AddRangeAsync(venues, ct);
        await db.SaveChangesAsync(ct);
        logger?.LogInformation("Seeded {Count} venues for {Destination}.", venues.Count, destination);
        return venues.Count;
    }

    private static Dataset? ReadEmbeddedDataset()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return null;

        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        return JsonSerializer.Deserialize<Dataset>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }

    private sealed record Dataset(string Destination, List<Row> Venues);

    private sealed record Row(
        string Name,
        string Category,
        decimal PricePerPerson,
        List<string>? DietaryTags,
        string HoursOpen,
        string HoursClose,
        double Lat,
        double Lng,
        string? Description,
        double Rating);
}
