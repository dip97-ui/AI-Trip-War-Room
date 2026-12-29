using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Application.Mapping;

public static class MappingExtensions
{
    public static UserResponse ToResponse(this User user) =>
        new(user.Id, user.Email, user.DisplayName, user.Role, user.BudgetCeiling, user.DietaryTags.ToList());

    public static TripResponse ToResponse(this Trip trip, IReadOnlyDictionary<Guid, User>? participants = null)
    {
        var people = trip.Participants
            .Select(p =>
            {
                var user = participants is not null && participants.TryGetValue(p.UserId, out var u) ? u : null;
                return new TripParticipantResponse(
                    p.UserId,
                    user?.DisplayName ?? "Traveller",
                    p.Role,
                    p.UserId == trip.LeaderUserId,
                    user?.BudgetCeiling ?? 0m,
                    user?.DietaryTags.ToList() ?? []);
            })
            .OrderByDescending(p => p.IsLeader)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new TripResponse(trip.Id, trip.Destination, trip.StartDate, trip.EndDate, trip.DayCount,
            trip.TotalBudget, trip.MaxParticipants, trip.Status, trip.InviteCode, trip.LeaderUserId,
            trip.CreatedAt, people);
    }

    public static ItineraryItemResponse ToResponse(this ItineraryItem item, Venue? venue) =>
        new(item.Id, item.VenueId, venue?.Name ?? "Unknown venue", venue?.Category ?? string.Empty,
            venue?.PricePerPerson ?? 0m, item.DayIndex, item.StartTime, item.EndTime, item.LifecycleStage,
            item.PositionVersion, item.PinnedByUserId, item.LockedByUserId);

    public static VoteResponse ToResponse(this Vote vote)
    {
        var tally = vote.CandidateItemIds.ToDictionary(id => id, id => vote.Ballots.Count(b => b.ChoiceItemId == id));
        return new VoteResponse(vote.Id, vote.TripId, vote.DayIndex, vote.SlotStart, vote.CandidateItemIds,
            vote.ClosesAt, vote.Status, vote.WinningItemId, tally);
    }

    public static ChatMessageResponse ToResponse(this ChatMessage message) =>
        new(message.Id, message.UserId, message.Type, message.Body, message.Ts);
}
