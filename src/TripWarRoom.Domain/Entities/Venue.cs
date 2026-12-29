using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;

namespace TripWarRoom.Domain.Entities;

/// <summary>A lodging or activity listing in the authored destination dataset (PRD 7.2 venue_metadata).</summary>
public class Venue
{
    private Venue() { }

    public Venue(Guid id, string destination, string name, string category, decimal pricePerPerson,
        IEnumerable<string> dietaryTags, TimeOnly hoursOpen, TimeOnly hoursClose, double lat, double lng,
        string description, double rating)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ValidationFailedException("Venue name is required.");
        if (string.IsNullOrWhiteSpace(destination)) throw new ValidationFailedException("Venue destination is required.");
        if (pricePerPerson < 0) throw new ValidationFailedException($"Venue '{name}': price per person cannot be negative.");
        if (lat is < -90 or > 90) throw new ValidationFailedException($"Venue '{name}': latitude must be between -90 and 90.");
        if (lng is < -180 or > 180) throw new ValidationFailedException($"Venue '{name}': longitude must be between -180 and 180.");
        if (hoursClose <= hoursOpen) throw new ValidationFailedException($"Venue '{name}': closing time must be after opening time.");
        if (rating is < 0 or > 5) throw new ValidationFailedException($"Venue '{name}': rating must be between 0 and 5.");

        Id = id;
        Destination = destination.Trim();
        Name = name.Trim();
        Category = category.Trim().ToLowerInvariant();
        PricePerPerson = decimal.Round(pricePerPerson, 2, MidpointRounding.AwayFromZero);
        HoursOpen = hoursOpen;
        HoursClose = hoursClose;
        Lat = lat;
        Lng = lng;
        Description = description?.Trim() ?? string.Empty;
        Rating = rating;
        SetDietaryTags(dietaryTags);
    }

    public Guid Id { get; private set; }
    public string Destination { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public decimal PricePerPerson { get; private set; }
    public TimeOnly HoursOpen { get; private set; }
    public TimeOnly HoursClose { get; private set; }
    public double Lat { get; private set; }
    public double Lng { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public double Rating { get; private set; }
    public List<string> DietaryTags { get; private set; } = [];

    public bool ServesDiet(string tag) => DietaryTags.Contains(tag, StringComparer.OrdinalIgnoreCase);

    private void SetDietaryTags(IEnumerable<string> tags)
    {
        DietaryTags.Clear();
        foreach (var tag in tags.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct())
        {
            if (!DietaryTagVocabulary.IsKnown(tag))
            {
                throw new ValidationFailedException($"Venue '{Name}': unknown dietary tag '{tag}'. Allowed: {DietaryTagVocabulary.Describe()}.");
            }
            DietaryTags.Add(tag);
        }
    }

    public double DistanceKmTo(double lat, double lng) => GeoDistance.Kilometres(Lat, Lng, lat, lng);
}
