using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Mapping;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Application.Services;

public interface IAnalyticsService
{
    Task<SessionAnalyticsResponse> SessionAsync(Guid tripId, Guid userId, CancellationToken ct = default);
    Task<DashboardResponse> DashboardAsync(Guid userId, CancellationToken ct = default);
}

public sealed class AnalyticsService(
    ITripRepository trips,
    IUserRepository users,
    IVenueRepository venues,
    IItineraryItemRepository items,
    IChatMessageRepository chat,
    IVoteRepository votes,
    IPresenceRepository presence,
    IRecommendationService recommendations) : IAnalyticsService
{
    public async Task<SessionAnalyticsResponse> SessionAsync(Guid tripId, Guid userId, CancellationToken ct = default)
    {
        var (trip, _, _) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);

        var board = await items.ListByTripAsync(tripId, ct);
        var messages = await chat.ListByTripAsync(tripId, 500, ct);
        var roomVotes = await votes.ListByTripAsync(tripId, ct);
        var presenceEvents = await presence.ListByTripAsync(tripId, ct);
        var participants = await users.ListAsync(trip.Participants.Select(p => p.UserId).ToArray(), ct);

        var venueIds = board.Select(i => i.VenueId).Distinct().ToArray();
        var venueRows = venueIds.Length == 0 ? new List<Venue>() : (await venues.ListAsync(venueIds, ct)).ToList();
        var venueLookup = venueRows.ToDictionary(v => v.Id);

        var lastActivity = new[]
        {
            messages.Count > 0 ? messages.Max(m => m.Ts) : trip.CreatedAt,
            presenceEvents.Count > 0 ? presenceEvents.Max(p => p.Ts) : trip.CreatedAt,
            board.Count > 0 ? board.Max(i => i.CreatedAt) : trip.CreatedAt
        }.Max();

        var prices = board.ToDictionary(i => i.Id, i => venueLookup.TryGetValue(i.VenueId, out var v) ? v.PricePerPerson : 0m);
        var openConflicts = Domain.Services.ConflictDetector
            .Detect(board, prices, trip.TotalBudget, participants.ToDictionary(p => p.Id, p => p.BudgetCeiling))
            .Count;
        var flagged = messages.Count(m => m.Type == ChatMessageType.Conflict);

        var budget = BoardService.BuildBudget(trip, board, venueLookup, participants);

        return new SessionAnalyticsResponse(
            trip.Id,
            trip.Destination,
            lastActivity - trip.CreatedAt,
            PeakConcurrentPlanners(presenceEvents),
            messages.Count(m => m.Type == ChatMessageType.AiAnswer),
            flagged,
            Math.Max(0, flagged - openConflicts),
            board.Count,
            roomVotes.Count(v => v.Status == VoteStatus.Resolved),
            budget.PerPerson);
    }

    public async Task<DashboardResponse> DashboardAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new Domain.Exceptions.NotFoundException("User not found.");
        var mine = await trips.ListForUserAsync(userId, ct);

        var active = new List<TripSummaryResponse>();
        var past = new List<SessionAnalyticsResponse>();

        foreach (var trip in mine.OrderByDescending(t => t.CreatedAt))
        {
            var board = await items.ListByTripAsync(trip.Id, ct);
            var venueRows = board.Count == 0
                ? new List<Venue>()
                : (await venues.ListAsync(board.Select(i => i.VenueId).Distinct().ToArray(), ct)).ToList();
            var planned = board.Sum(i => venueRows.FirstOrDefault(v => v.Id == i.VenueId)?.PricePerPerson ?? 0m);

            if (trip.Status == TripStatus.Finalized)
            {
                past.Add(await SessionAsync(trip.Id, userId, ct));
            }
            else
            {
                active.Add(new TripSummaryResponse(trip.Id, trip.Destination, trip.StartDate, trip.EndDate,
                    trip.Status, board.Count, planned, trip.LeaderUserId == userId));
            }
        }

        var destination = mine.OrderByDescending(t => t.CreatedAt).FirstOrDefault()?.Destination;
        var rail = destination is null
            ? new List<RecommendationResponse>()
            : (await recommendations.RecommendAsync(userId, destination, 5, ct)).ToList();

        return new DashboardResponse(user.ToResponse(), active, past, rail);
    }

    /// <summary>Sweep-line over the persisted socket connect/disconnect log, so the number is measured, not estimated.</summary>
    internal static int PeakConcurrentPlanners(IReadOnlyList<RoomPresenceEvent> events)
    {
        var current = 0;
        var peak = 0;

        foreach (var e in events.OrderBy(e => e.Ts).ThenBy(e => e.Joined ? 1 : 0))
        {
            current += e.Joined ? 1 : -1;
            if (current > peak) peak = current;
        }

        return peak;
    }
}
