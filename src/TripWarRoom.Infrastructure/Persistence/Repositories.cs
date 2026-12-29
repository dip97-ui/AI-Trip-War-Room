using Microsoft.EntityFrameworkCore;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Infrastructure.Persistence;

// Note on ordering: SQLite cannot ORDER BY a DateTimeOffset column, so timestamp ordering happens in
// memory in these repositories. The result sets are small (one room, one user) and the same code then
// behaves identically on SQL Server and on SQLite.

/// <summary>
/// Single save point for the whole unit of work. A lost optimistic-concurrency race is translated
/// into a domain exception here so the application layer never sees an EF type.
/// </summary>
public sealed class EfUnitOfWork(TripWarRoomDbContext db) : IUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            return await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrentUpdateException($"A concurrent update won the race: {ex.Message}");
        }
    }
}

public sealed class UserRepository(TripWarRoomDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

    public async Task<IReadOnlyList<User>> ListAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return [];
        return await db.Users.Where(u => ids.Contains(u.Id)).ToListAsync(ct);
    }

    public async Task AddAsync(User user, CancellationToken ct = default) => await db.Users.AddAsync(user, ct);
}

public sealed class TripRepository(TripWarRoomDbContext db) : ITripRepository
{
    public Task<Trip?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Trips.Include(t => t.Participants).FirstOrDefaultAsync(t => t.Id == id, ct);

    public Task<Trip?> GetByInviteCodeAsync(string inviteCode, CancellationToken ct = default) =>
        db.Trips.Include(t => t.Participants).FirstOrDefaultAsync(t => t.InviteCode == inviteCode, ct);

    public async Task<IReadOnlyList<Trip>> ListForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var rows = await db.Trips
            .Include(t => t.Participants)
            .Where(t => t.LeaderUserId == userId || t.Participants.Any(p => p.UserId == userId))
            .ToListAsync(ct);
        return rows.OrderByDescending(t => t.CreatedAt).ToList();
    }

    public async Task AddAsync(Trip trip, CancellationToken ct = default) => await db.Trips.AddAsync(trip, ct);
}

public sealed class ItineraryItemRepository(TripWarRoomDbContext db) : IItineraryItemRepository
{
    public Task<ItineraryItem?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.ItineraryItems.FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task<IReadOnlyList<ItineraryItem>> ListByTripAsync(Guid tripId, CancellationToken ct = default) =>
        await db.ItineraryItems.Where(i => i.TripId == tripId)
            .OrderBy(i => i.DayIndex).ThenBy(i => i.StartTime)
            .ToListAsync(ct);

    public async Task AddAsync(ItineraryItem item, CancellationToken ct = default) => await db.ItineraryItems.AddAsync(item, ct);

    public void Remove(ItineraryItem item) => db.ItineraryItems.Remove(item);
}

public sealed class VenueRepository(TripWarRoomDbContext db) : IVenueRepository
{
    public Task<Venue?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Venues.FirstOrDefaultAsync(v => v.Id == id, ct);

    public async Task<IReadOnlyList<Venue>> ListByDestinationAsync(string destination, CancellationToken ct = default)
    {
        var normalised = (destination ?? string.Empty).Trim().ToLowerInvariant();
        return await db.Venues
            .Where(v => v.Destination.ToLower() == normalised)
            .OrderBy(v => v.Name)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Venue>> ListAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return [];
        return await db.Venues.Where(v => ids.Contains(v.Id)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> ListDestinationsAsync(CancellationToken ct = default) =>
        await db.Venues.Select(v => v.Destination).Distinct().OrderBy(d => d).ToListAsync(ct);

    public async Task AddAsync(Venue venue, CancellationToken ct = default) => await db.Venues.AddAsync(venue, ct);

    public async Task AddRangeAsync(IEnumerable<Venue> venues, CancellationToken ct = default) =>
        await db.Venues.AddRangeAsync(venues, ct);

    public async Task<int> CountByDestinationAsync(string destination, CancellationToken ct = default)
    {
        var normalised = (destination ?? string.Empty).Trim().ToLowerInvariant();
        return await db.Venues.CountAsync(v => v.Destination.ToLower() == normalised, ct);
    }

    public async Task RemoveByDestinationAsync(string destination, CancellationToken ct = default)
    {
        var normalised = (destination ?? string.Empty).Trim().ToLowerInvariant();
        var existing = await db.Venues.Where(v => v.Destination.ToLower() == normalised).ToListAsync(ct);
        db.Venues.RemoveRange(existing);
    }
}

public sealed class ChatMessageRepository(TripWarRoomDbContext db) : IChatMessageRepository
{
    public async Task<IReadOnlyList<ChatMessage>> ListByTripAsync(Guid tripId, int limit, CancellationToken ct = default)
    {
        var rows = await db.ChatMessages.Where(m => m.TripId == tripId).ToListAsync(ct);
        return rows.OrderByDescending(m => m.Ts).Take(limit).OrderBy(m => m.Ts).ToList();
    }

    public async Task AddAsync(ChatMessage message, CancellationToken ct = default) =>
        await db.ChatMessages.AddAsync(message, ct);
}

public sealed class VoteRepository(TripWarRoomDbContext db) : IVoteRepository
{
    public Task<Vote?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Votes.Include(v => v.Ballots).FirstOrDefaultAsync(v => v.Id == id, ct);

    public Task<Vote?> GetOpenForSlotAsync(Guid tripId, int dayIndex, CancellationToken ct = default) =>
        db.Votes.Include(v => v.Ballots)
            .FirstOrDefaultAsync(v => v.TripId == tripId && v.DayIndex == dayIndex && v.Status == Domain.Enums.VoteStatus.Open, ct);

    public async Task<IReadOnlyList<Vote>> ListByTripAsync(Guid tripId, CancellationToken ct = default)
    {
        var rows = await db.Votes.Include(v => v.Ballots).Where(v => v.TripId == tripId).ToListAsync(ct);
        return rows.OrderByDescending(v => v.OpenedAt).ToList();
    }

    public async Task AddAsync(Vote vote, CancellationToken ct = default) => await db.Votes.AddAsync(vote, ct);
}

public sealed class InteractionRepository(TripWarRoomDbContext db) : IInteractionRepository
{
    public async Task AddAsync(Interaction interaction, CancellationToken ct = default) =>
        await db.Interactions.AddAsync(interaction, ct);

    public async Task AddRangeAsync(IEnumerable<Interaction> interactions, CancellationToken ct = default) =>
        await db.Interactions.AddRangeAsync(interactions, ct);

    public async Task<IReadOnlyList<Interaction>> ListByUserAsync(Guid userId, CancellationToken ct = default)
    {
        var rows = await db.Interactions.Where(i => i.UserId == userId).ToListAsync(ct);
        return rows.OrderByDescending(i => i.CreatedAt).ToList();
    }

    public async Task<IReadOnlyList<Interaction>> ListAllAsync(int limit = 5000, CancellationToken ct = default)
    {
        var rows = await db.Interactions.Take(limit).ToListAsync(ct);
        return rows.OrderByDescending(i => i.CreatedAt).ToList();
    }
}

public sealed class RefreshTokenRepository(TripWarRoomDbContext db) : IRefreshTokenRepository
{
    public async Task AddAsync(RefreshToken token, CancellationToken ct = default) =>
        await db.RefreshTokens.AddAsync(token, ct);

    public Task<RefreshToken?> GetAsync(string tokenHash, CancellationToken ct = default) =>
        db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var token in active) token.RevokedAt = DateTimeOffset.UtcNow;
    }
}

public sealed class PresenceRepository(TripWarRoomDbContext db) : IPresenceRepository
{
    public async Task AddAsync(RoomPresenceEvent presenceEvent, CancellationToken ct = default) =>
        await db.RoomPresenceEvents.AddAsync(presenceEvent, ct);

    public async Task<IReadOnlyList<RoomPresenceEvent>> ListByTripAsync(Guid tripId, CancellationToken ct = default)
    {
        var rows = await db.RoomPresenceEvents.Where(p => p.TripId == tripId).ToListAsync(ct);
        return rows.OrderBy(p => p.Ts).ToList();
    }
}
