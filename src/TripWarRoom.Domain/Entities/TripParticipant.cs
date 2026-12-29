using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Domain.Entities;

public class TripParticipant
{
    private TripParticipant() { }

    internal TripParticipant(Guid tripId, Guid userId, TripRole role, DateTimeOffset joinedAt)
    {
        TripId = tripId;
        UserId = userId;
        Role = role;
        JoinedAt = joinedAt;
    }

    public Guid TripId { get; private set; }
    public Guid UserId { get; private set; }
    public TripRole Role { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }
    public User? User { get; private set; }

    internal void ChangeRole(TripRole role) => Role = role;
}
