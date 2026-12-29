using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Application.Abstractions;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<IReadOnlyList<User>> ListAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
}

public interface ITripRepository
{
    Task<Trip?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Trip?> GetByInviteCodeAsync(string inviteCode, CancellationToken ct = default);
    Task<IReadOnlyList<Trip>> ListForUserAsync(Guid userId, CancellationToken ct = default);
    Task AddAsync(Trip trip, CancellationToken ct = default);
}

public interface IItineraryItemRepository
{
    Task<ItineraryItem?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<ItineraryItem>> ListByTripAsync(Guid tripId, CancellationToken ct = default);
    Task AddAsync(ItineraryItem item, CancellationToken ct = default);
    void Remove(ItineraryItem item);
}

public interface IVenueRepository
{
    Task<Venue?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Venue>> ListByDestinationAsync(string destination, CancellationToken ct = default);
    Task<IReadOnlyList<Venue>> ListAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListDestinationsAsync(CancellationToken ct = default);
    Task AddAsync(Venue venue, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<Venue> venues, CancellationToken ct = default);
    Task RemoveByDestinationAsync(string destination, CancellationToken ct = default);
    Task<int> CountByDestinationAsync(string destination, CancellationToken ct = default);
}

public interface IChatMessageRepository
{
    Task<IReadOnlyList<ChatMessage>> ListByTripAsync(Guid tripId, int limit, CancellationToken ct = default);
    Task AddAsync(ChatMessage message, CancellationToken ct = default);
}

public interface IVoteRepository
{
    Task<Vote?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Vote?> GetOpenForSlotAsync(Guid tripId, int dayIndex, CancellationToken ct = default);
    Task<IReadOnlyList<Vote>> ListByTripAsync(Guid tripId, CancellationToken ct = default);
    Task AddAsync(Vote vote, CancellationToken ct = default);
}

public interface IInteractionRepository
{
    Task AddAsync(Interaction interaction, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<Interaction> interactions, CancellationToken ct = default);
    Task<IReadOnlyList<Interaction>> ListByUserAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<Interaction>> ListAllAsync(int limit = 5000, CancellationToken ct = default);
}

public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken token, CancellationToken ct = default);
    Task<RefreshToken?> GetAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default);
}
