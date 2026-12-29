using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Mapping;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;

namespace TripWarRoom.Application.Services;

public interface ITripService
{
    Task<TripResponse> CreateAsync(Guid userId, CreateTripRequest request, CancellationToken ct = default);
    Task<TripResponse> JoinAsync(Guid userId, JoinTripRequest request, CancellationToken ct = default);
    Task<TripResponse> GetAsync(Guid tripId, Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<TripResponse>> ListMineAsync(Guid userId, CancellationToken ct = default);
    Task<TripResponse> ChangeParticipantRoleAsync(Guid tripId, Guid actorId, Guid targetUserId, TripRole role, CancellationToken ct = default);
    Task<TripResponse> RemoveParticipantAsync(Guid tripId, Guid actorId, Guid targetUserId, CancellationToken ct = default);
    Task<TripResponse> TransferLeadershipAsync(Guid tripId, Guid actorId, Guid newLeaderId, CancellationToken ct = default);
}

public sealed class TripService(
    ITripRepository trips,
    IUserRepository users,
    IVenueRepository venues,
    IChatMessageRepository chat,
    ITripEventPublisher publisher,
    IUnitOfWork unitOfWork) : ITripService
{
    public async Task<TripResponse> CreateAsync(Guid userId, CreateTripRequest request, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new NotFoundException("User not found.");

        var destinationVenues = await venues.CountByDestinationAsync(request.Destination, ct);
        if (destinationVenues == 0)
        {
            var known = await venues.ListDestinationsAsync(ct);
            throw new ValidationFailedException(
                $"No venue dataset is loaded for '{request.Destination}'. Loaded destinations: {(known.Count == 0 ? "none" : string.Join(", ", known))}.");
        }

        var trip = new Trip(Guid.NewGuid(), user.Id, request.Destination, request.StartDate, request.EndDate,
            request.TotalBudget, request.MaxParticipants ?? 8, InviteCodes.Generate());
        trip.AddParticipant(user.Id, TripRole.Planner);

        await trips.AddAsync(trip, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return await MapAsync(trip, ct);
    }

    public async Task<TripResponse> JoinAsync(Guid userId, JoinTripRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.InviteCode)) throw new ValidationFailedException("An invite code is required.");

        var trip = await trips.GetByInviteCodeAsync(request.InviteCode.Trim().ToUpperInvariant(), ct)
            ?? throw new NotFoundException("That invite code does not match any trip room.");

        var alreadyIn = trip.IsParticipant(userId);
        trip.AddParticipant(userId, request.Role ?? TripRole.Planner);
        await unitOfWork.SaveChangesAsync(ct);

        if (!alreadyIn)
        {
            var joiner = await users.GetByIdAsync(userId, ct);
            await chat.AddAsync(new ChatMessage(Guid.NewGuid(), trip.Id, null, ChatMessageType.System,
                $"{joiner?.DisplayName ?? "A traveller"} joined the room."), ct);
            await unitOfWork.SaveChangesAsync(ct);
            await publisher.PublishAsync(trip.Id, "trip.presence.update",
                new { participantId = userId, action = "joined", participantCount = trip.Participants.Count }, ct);
        }

        return await MapAsync(trip, ct);
    }

    public async Task<TripResponse> GetAsync(Guid tripId, Guid userId, CancellationToken ct = default)
    {
        var (trip, _, _) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        return await MapAsync(trip, ct);
    }

    public async Task<IReadOnlyList<TripResponse>> ListMineAsync(Guid userId, CancellationToken ct = default)
    {
        var mine = await trips.ListForUserAsync(userId, ct);
        var result = new List<TripResponse>(mine.Count);
        foreach (var trip in mine) result.Add(await MapAsync(trip, ct));
        return result;
    }

    public async Task<TripResponse> ChangeParticipantRoleAsync(Guid tripId, Guid actorId, Guid targetUserId, TripRole role, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, actorId, ct);
        BoardStateMachine.EnsureCanModerate(actor);

        trip.ChangeParticipantRole(targetUserId, role);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(trip, ct);
    }

    public async Task<TripResponse> RemoveParticipantAsync(Guid tripId, Guid actorId, Guid targetUserId, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, actorId, ct);
        BoardStateMachine.EnsureCanModerate(actor);

        trip.RemoveParticipant(targetUserId);
        await unitOfWork.SaveChangesAsync(ct);
        await publisher.PublishAsync(tripId, "trip.presence.update",
            new { participantId = targetUserId, action = "removed", participantCount = trip.Participants.Count }, ct);
        return await MapAsync(trip, ct);
    }

    public async Task<TripResponse> TransferLeadershipAsync(Guid tripId, Guid actorId, Guid newLeaderId, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, actorId, ct);
        BoardStateMachine.EnsureCanModerate(actor);

        trip.TransferLeadership(newLeaderId);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(trip, ct);
    }

    private async Task<TripResponse> MapAsync(Trip trip, CancellationToken ct)
    {
        var ids = trip.Participants.Select(p => p.UserId).Append(trip.LeaderUserId).Distinct().ToArray();
        var people = await users.ListAsync(ids, ct);
        return trip.ToResponse(people.ToDictionary(u => u.Id));
    }
}
