using TripWarRoom.Application.Abstractions;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;

namespace TripWarRoom.Application.Services;

/// <summary>
/// Single place that answers "may this user act on this trip, and as what". Every board and vote
/// operation goes through it so RBAC cannot drift between the REST layer and the socket gateway.
/// </summary>
public static class TripAccess
{
    public static async Task<(Trip Trip, User User, BoardActor Actor)> ResolveAsync(
        ITripRepository trips,
        IUserRepository users,
        Guid tripId,
        Guid userId,
        CancellationToken ct)
    {
        var trip = await trips.GetByIdAsync(tripId, ct) ?? throw new NotFoundException("Trip not found.");
        var user = await users.GetByIdAsync(userId, ct) ?? throw new NotFoundException("User not found.");

        if (!trip.IsParticipant(userId))
        {
            throw new ForbiddenActionException("You are not a participant of this trip room.");
        }

        return (trip, user, BoardActor.For(trip, user));
    }
}
