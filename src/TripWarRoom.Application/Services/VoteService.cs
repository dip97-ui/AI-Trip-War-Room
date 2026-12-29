using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Mapping;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;

namespace TripWarRoom.Application.Services;

public interface IVoteService
{
    Task<VoteResponse> OpenAsync(Guid tripId, Guid userId, OpenVoteRequest request, CancellationToken ct = default);
    Task<VoteResponse> CastAsync(Guid tripId, Guid userId, Guid voteId, CastVoteRequest request, CancellationToken ct = default);
    Task<VoteResponse> ResolveAsync(Guid tripId, Guid userId, Guid voteId, CancellationToken ct = default);
}

public sealed class VoteService(
    ITripRepository trips,
    IUserRepository users,
    IItineraryItemRepository items,
    IVenueRepository venues,
    IVoteRepository votes,
    IChatMessageRepository chat,
    ITripEventPublisher publisher,
    IUnitOfWork unitOfWork) : IVoteService
{
    public async Task<VoteResponse> OpenAsync(Guid tripId, Guid userId, OpenVoteRequest request, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);

        if (request.CandidateItemIds is null || request.CandidateItemIds.Count < 2)
            throw new ValidationFailedException("A contested-slot vote needs at least two candidate items.");
        if (request.ClosesInSeconds is < 10 or > 3600)
            throw new ValidationFailedException("A vote must close between 10 seconds and 1 hour from now.");

        var candidates = new List<ItineraryItem>();
        foreach (var candidateId in request.CandidateItemIds.Distinct())
        {
            var item = await items.GetByIdAsync(candidateId, ct) ?? throw new NotFoundException($"Itinerary item {candidateId} not found.");
            if (item.TripId != tripId) throw new ValidationFailedException("Every candidate must belong to this trip.");
            if (item.DayIndex != request.DayIndex) throw new ValidationFailedException("Every candidate must sit on the day being voted on.");
            candidates.Add(item);
        }

        if (await votes.GetOpenForSlotAsync(tripId, request.DayIndex, ct) is not null)
            throw new IllegalStageTransitionException("There is already an open vote for that day.");

        foreach (var candidate in candidates) BoardStateMachine.OpenVote(candidate, actor);

        var vote = new Vote(Guid.NewGuid(), tripId, userId, request.DayIndex, request.SlotStart,
            candidates.Select(c => c.Id).ToList(), DateTimeOffset.UtcNow.AddSeconds(request.ClosesInSeconds));

        await votes.AddAsync(vote, ct);
        await chat.AddAsync(new ChatMessage(Guid.NewGuid(), tripId, null, ChatMessageType.System,
            $"A vote is open for day {request.DayIndex + 1} at {request.SlotStart:HH\\:mm} until {vote.ClosesAt:HH\\:mm} UTC."), ct);
        await unitOfWork.SaveChangesAsync(ct);

        var response = vote.ToResponse();
        await publisher.PublishAsync(tripId, "trip.vote.open", response, ct);
        foreach (var candidate in candidates)
        {
            await publisher.PublishAsync(tripId, "trip.board.update", candidate.ToResponse(null), ct);
        }

        return response;
    }

    public async Task<VoteResponse> CastAsync(Guid tripId, Guid userId, Guid voteId, CastVoteRequest request, CancellationToken ct = default)
    {
        var (trip, _, _) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);

        var vote = await votes.GetByIdAsync(voteId, ct) ?? throw new NotFoundException("Vote not found.");
        if (vote.TripId != trip.Id) throw new NotFoundException("That vote belongs to a different trip.");

        vote.Cast(userId, request.ChoiceItemId, DateTimeOffset.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);

        var response = vote.ToResponse();
        await publisher.PublishAsync(tripId, "trip.vote.cast", response, ct);
        return response;
    }

    public async Task<VoteResponse> ResolveAsync(Guid tripId, Guid userId, Guid voteId, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);

        var vote = await votes.GetByIdAsync(voteId, ct) ?? throw new NotFoundException("Vote not found.");
        if (vote.TripId != trip.Id) throw new NotFoundException("That vote belongs to a different trip.");

        var closingTimeReached = DateTimeOffset.UtcNow >= vote.ClosesAt;
        if (!actor.CanLock && !closingTimeReached)
            throw new ForbiddenActionException("Only the Trip Leader can resolve a vote before its closing time.");

        var winnerId = vote.Resolve();
        await unitOfWork.SaveChangesAsync(ct);

        Venue? winnerVenue = null;

        // The winning option is applied to the board and finalized; the losing candidates leave the slot.
        foreach (var candidateId in vote.CandidateItemIds)
        {
            var item = await items.GetByIdAsync(candidateId, ct);
            if (item is null) continue;

            if (candidateId == winnerId)
            {
                BoardStateMachine.Lock(item, actor);
                await unitOfWork.SaveChangesAsync(ct);
                winnerVenue = await venues.GetByIdAsync(item.VenueId, ct);
                await publisher.PublishAsync(tripId, "trip.board.update", item.ToResponse(winnerVenue), ct);
            }
            else
            {
                items.Remove(item);
                await unitOfWork.SaveChangesAsync(ct);
                await publisher.PublishAsync(tripId, "trip.board.removed", new { itemId = candidateId }, ct);
            }
        }

        await chat.AddAsync(new ChatMessage(Guid.NewGuid(), tripId, null, ChatMessageType.System,
            $"Vote closed. The room picked {winnerVenue?.Name ?? "the winning option"}."), ct);
        await unitOfWork.SaveChangesAsync(ct);

        var response = vote.ToResponse();
        await publisher.PublishAsync(tripId, "trip.vote.resolved", response, ct);
        return response;
    }
}
