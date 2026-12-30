using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Mapping;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;

namespace TripWarRoom.Application.Services;

public enum BudgetSplitMode { Even, Weighted }

public interface IBoardService
{
    Task<BoardSnapshotResponse> GetSnapshotAsync(Guid tripId, Guid userId, CancellationToken ct = default);
    Task<ItineraryItemResponse> PinAsync(Guid tripId, Guid userId, PinItemRequest request, CancellationToken ct = default);
    Task<ItineraryItemResponse> MoveAsync(Guid tripId, Guid userId, Guid itemId, MoveItemRequest request, CancellationToken ct = default);
    Task<ItineraryItemResponse> LockAsync(Guid tripId, Guid userId, Guid itemId, CancellationToken ct = default);
    Task<ItineraryItemResponse> UnlockAsync(Guid tripId, Guid userId, Guid itemId, CancellationToken ct = default);
    Task RemoveAsync(Guid tripId, Guid userId, Guid itemId, CancellationToken ct = default);
    Task<BudgetSummaryResponse> GetBudgetAsync(Guid tripId, Guid userId, BudgetSplitMode mode, CancellationToken ct = default);
}

public sealed class BoardService(
    ITripRepository trips,
    IUserRepository users,
    IVenueRepository venues,
    IItineraryItemRepository items,
    IVoteRepository votes,
    IChatMessageRepository chat,
    IInteractionRepository interactions,
    ITripEventPublisher publisher,
    IUnitOfWork unitOfWork) : IBoardService
{
    public async Task<BoardSnapshotResponse> GetSnapshotAsync(Guid tripId, Guid userId, CancellationToken ct = default)
    {
        var (trip, _, _) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        return await BuildSnapshotAsync(trip, ct);
    }

    public async Task<ItineraryItemResponse> PinAsync(Guid tripId, Guid userId, PinItemRequest request, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        BoardStateMachine.EnsureCanPin(actor);

        var venue = await venues.GetByIdAsync(request.VenueId, ct) ?? throw new NotFoundException("That venue is not in the catalogue.");
        if (!string.Equals(venue.Destination, trip.Destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationFailedException($"'{venue.Name}' is in {venue.Destination}, but this trip is planning {trip.Destination}.");
        }

        if (request.DayIndex >= trip.DayCount)
        {
            throw new ValidationFailedException($"Day {request.DayIndex + 1} is outside this trip ({trip.DayCount} days).");
        }

        var item = new ItineraryItem(Guid.NewGuid(), tripId, venue.Id, request.DayIndex, request.StartTime, request.EndTime, userId);
        await items.AddAsync(item, ct);
        await interactions.AddAsync(new Interaction(Guid.NewGuid(), userId, tripId, trip.Destination, venue.Category, true, venue.Id), ct);
        await unitOfWork.SaveChangesAsync(ct);

        var response = item.ToResponse(venue);
        await publisher.PublishAsync(tripId, "trip.board.update", response, ct);
        await PublishConflictsAndBudgetAsync(trip, ct);

        return response;
    }

    public async Task<ItineraryItemResponse> MoveAsync(Guid tripId, Guid userId, Guid itemId, MoveItemRequest request, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        var item = await items.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Itinerary item not found.");
        if (item.TripId != tripId) throw new NotFoundException("That item belongs to a different trip.");

        BoardStateMachine.Move(item, request.DayIndex, request.StartTime, request.EndTime, request.PositionVersion, actor);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (ConcurrentUpdateException)
        {
            // Another planner won the race between our read and our write: report the current server
            // state instead of overwriting it (PRD 6.1 acceptance criteria).
            var current = await items.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Itinerary item not found.");
            await publisher.PublishAsync(tripId, "trip.board.rejected", new
            {
                itemId,
                expectedPositionVersion = request.PositionVersion,
                currentVersion = current.PositionVersion,
                reason = "stale-position-version"
            }, ct);

            throw new PositionVersionConflictException(itemId, request.PositionVersion, current.PositionVersion);
        }

        var venue = await venues.GetByIdAsync(item.VenueId, ct);
        var response = item.ToResponse(venue);
        await publisher.PublishAsync(tripId, "trip.board.update", response, ct);
        await PublishConflictsAndBudgetAsync(trip, ct);

        return response;
    }

    public async Task<ItineraryItemResponse> LockAsync(Guid tripId, Guid userId, Guid itemId, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        var item = await items.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Itinerary item not found.");
        if (item.TripId != tripId) throw new NotFoundException("That item belongs to a different trip.");

        BoardStateMachine.Lock(item, actor);
        await unitOfWork.SaveChangesAsync(ct);

        var venue = await venues.GetByIdAsync(item.VenueId, ct);
        var response = item.ToResponse(venue);
        await publisher.PublishAsync(tripId, "trip.board.update", response, ct);
        return response;
    }

    public async Task<ItineraryItemResponse> UnlockAsync(Guid tripId, Guid userId, Guid itemId, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        var item = await items.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Itinerary item not found.");
        if (item.TripId != tripId) throw new NotFoundException("That item belongs to a different trip.");

        BoardStateMachine.Unlock(item, actor);
        await unitOfWork.SaveChangesAsync(ct);

        var venue = await venues.GetByIdAsync(item.VenueId, ct);
        var response = item.ToResponse(venue);
        await publisher.PublishAsync(tripId, "trip.board.update", response, ct);
        return response;
    }

    public async Task RemoveAsync(Guid tripId, Guid userId, Guid itemId, CancellationToken ct = default)
    {
        var (trip, _, actor) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        var item = await items.GetByIdAsync(itemId, ct) ?? throw new NotFoundException("Itinerary item not found.");
        if (item.TripId != tripId) throw new NotFoundException("That item belongs to a different trip.");

        BoardStateMachine.Remove(item, actor);
        items.Remove(item);
        await unitOfWork.SaveChangesAsync(ct);

        await publisher.PublishAsync(tripId, "trip.board.removed", new { itemId }, ct);
        await PublishConflictsAndBudgetAsync(trip, ct);
    }

    public async Task<BudgetSummaryResponse> GetBudgetAsync(Guid tripId, Guid userId, BudgetSplitMode mode, CancellationToken ct = default)
    {
        var (trip, _, _) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        var board = await items.ListByTripAsync(tripId, ct);
        var venueLookup = await LoadVenuesAsync(board, ct);
        var participants = await users.ListAsync(trip.Participants.Select(p => p.UserId).ToArray(), ct);
        return BuildBudget(trip, board, venueLookup, participants, mode);
    }

    internal static BudgetSummaryResponse BuildBudget(
        Trip trip,
        IReadOnlyList<ItineraryItem> board,
        IReadOnlyDictionary<Guid, Venue> venueLookup,
        IReadOnlyList<User> participants,
        BudgetSplitMode mode = BudgetSplitMode.Even)
    {
        var planned = board.Sum(i => venueLookup.TryGetValue(i.VenueId, out var v) ? v.PricePerPerson : 0m);
        var participantIds = participants.Select(p => p.Id).ToList();

        IReadOnlyList<MoneyShare> shares = mode == BudgetSplitMode.Weighted && participants.Count > 0
            ? BudgetCalculator.WeightedSplit(planned, participants
                .Select(p => new WeightedParticipant(p.Id, p.BudgetCeiling > 0 ? p.BudgetCeiling : 1m))
                .ToList())
            : BudgetCalculator.EvenSplit(planned, participantIds);

        var perPerson = shares
            .Select(share =>
            {
                var user = participants.First(p => p.Id == share.UserId);
                var over = user.BudgetCeiling > 0 && share.Amount > user.BudgetCeiling;
                return new BudgetShareResponse(user.Id, user.DisplayName, share.Amount, user.BudgetCeiling, over);
            })
            .OrderByDescending(s => s.Total)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new BudgetSummaryResponse(trip.TotalBudget, decimal.Round(planned, 2), decimal.Round(trip.TotalBudget - planned, 2),
            perPerson, planned > trip.TotalBudget || perPerson.Any(p => p.OverCeiling));
    }

    internal async Task<BoardSnapshotResponse> BuildSnapshotAsync(Trip trip, CancellationToken ct)
    {
        var board = await items.ListByTripAsync(trip.Id, ct);
        var venueLookup = await LoadVenuesAsync(board, ct);
        var participants = await users.ListAsync(trip.Participants.Select(p => p.UserId).ToArray(), ct);
        var budget = BuildBudget(trip, board, venueLookup, participants);
        var conflicts = DetectConflicts(trip, board, venueLookup, participants);
        var roomVotes = await votes.ListByTripAsync(trip.Id, ct);

        return new BoardSnapshotResponse(
            trip.Id,
            trip.Destination,
            board.Select(i => i.ToResponse(venueLookup.GetValueOrDefault(i.VenueId))).OrderBy(i => i.DayIndex).ThenBy(i => i.StartTime).ToList(),
            budget,
            conflicts,
            roomVotes.Select(v => v.ToResponse()).ToList(),
            publisher.ConnectedParticipants(trip.Id).ToList(),
            DateTimeOffset.UtcNow);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, HashSet<string>> OpenConflicts = new();

    /// <summary>
    /// Re-evaluates the board and reports only conflicts that have just appeared. A conflict that was
    /// already open is not logged again, and one that has cleared drops out of the set, so the count of
    /// flagged conflicts reflects real events rather than the number of board mutations.
    /// </summary>
    private async Task PublishConflictsAndBudgetAsync(Trip trip, CancellationToken ct)
    {
        var board = await items.ListByTripAsync(trip.Id, ct);
        var venueLookup = await LoadVenuesAsync(board, ct);
        var participants = await users.ListAsync(trip.Participants.Select(p => p.UserId).ToArray(), ct);
        var conflicts = DetectConflicts(trip, board, venueLookup, participants);

        static string Key(ConflictResponse conflict) =>
            $"{conflict.Type}:{string.Join(',', conflict.ItemIds.OrderBy(id => id))}:{conflict.Details}";

        var current = conflicts.Select(Key).ToHashSet();
        var known = OpenConflicts.GetOrAdd(trip.Id, _ => []);

        List<ConflictResponse> opened;
        lock (known)
        {
            opened = conflicts.Where(conflict => !known.Contains(Key(conflict))).ToList();
            known.Clear();
            foreach (var key in current) known.Add(key);
        }

        foreach (var conflict in opened)
        {
            await chat.AddAsync(new ChatMessage(Guid.NewGuid(), trip.Id, null, Domain.Enums.ChatMessageType.Conflict,
                $"{conflict.Type}: {conflict.Details}"), ct);
            await publisher.PublishAsync(trip.Id, "trip.board.conflict", conflict, ct);
        }

        if (opened.Count > 0) await unitOfWork.SaveChangesAsync(ct);

        await publisher.PublishAsync(trip.Id, "trip.budget.update", BuildBudget(trip, board, venueLookup, participants), ct);
    }

    private static IReadOnlyList<ConflictResponse> DetectConflicts(
        Trip trip,
        IReadOnlyList<ItineraryItem> board,
        IReadOnlyDictionary<Guid, Venue> venueLookup,
        IReadOnlyList<User> participants)
    {
        var prices = board.ToDictionary(
            i => i.Id,
            i => venueLookup.TryGetValue(i.VenueId, out var v) ? v.PricePerPerson : 0m);

        var ceilings = participants.ToDictionary(p => p.Id, p => p.BudgetCeiling);

        return ConflictDetector.Detect(board, prices, trip.TotalBudget, ceilings)
            .Select(c => new ConflictResponse(c.Type, c.ItemIds, c.Details))
            .ToList();
    }

    private async Task<IReadOnlyDictionary<Guid, Venue>> LoadVenuesAsync(IReadOnlyList<ItineraryItem> board, CancellationToken ct)
    {
        var ids = board.Select(i => i.VenueId).Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, Venue>();
        var found = await venues.ListAsync(ids, ct);
        return found.ToDictionary(v => v.Id);
    }
}
