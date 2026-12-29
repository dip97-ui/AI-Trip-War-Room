using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Mapping;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Application.Services;

public interface IChatService
{
    Task<ChatMessageResponse> PostAsync(Guid tripId, Guid userId, string body, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessageResponse>> HistoryAsync(Guid tripId, Guid userId, int limit = 100, CancellationToken ct = default);
}

public sealed class ChatService(
    ITripRepository trips,
    IUserRepository users,
    IChatMessageRepository messages,
    ITripEventPublisher publisher,
    IUnitOfWork unitOfWork) : IChatService
{
    public async Task<ChatMessageResponse> PostAsync(Guid tripId, Guid userId, string body, CancellationToken ct = default)
    {
        var (trip, _, _) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);

        var message = new ChatMessage(Guid.NewGuid(), trip.Id, userId, ChatMessageType.Chat, body ?? string.Empty);
        await messages.AddAsync(message, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var response = message.ToResponse();
        await publisher.PublishAsync(tripId, "trip.chat.message", response, ct);
        return response;
    }

    public async Task<IReadOnlyList<ChatMessageResponse>> HistoryAsync(Guid tripId, Guid userId, int limit = 100, CancellationToken ct = default)
    {
        await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);
        var history = await messages.ListByTripAsync(tripId, Math.Clamp(limit, 1, 500), ct);
        return history.Select(m => m.ToResponse()).ToList();
    }
}
