namespace TripWarRoom.Domain.Entities;

/// <summary>An implicit or explicit signal used to train the recommendation model (PRD 7.2 interactions).</summary>
public class Interaction
{
    private Interaction() { }

    public Interaction(Guid id, Guid userId, Guid tripId, string destination, string category, bool liked, Guid? venueId = null)
    {
        Id = id;
        UserId = userId;
        TripId = tripId;
        Destination = destination;
        Category = category;
        Liked = liked;
        VenueId = venueId;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid TripId { get; private set; }
    public Guid? VenueId { get; private set; }
    public string Destination { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public bool Liked { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
