using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Domain.Entities;

public class ChatMessage
{
    private ChatMessage() { }

    public ChatMessage(Guid id, Guid tripId, Guid? userId, ChatMessageType type, string body, string? correlationId = null)
    {
        if (string.IsNullOrWhiteSpace(body)) throw new ValidationFailedException("A message cannot be empty.");
        if (body.Length > 2000) throw new ValidationFailedException("A message cannot be longer than 2000 characters.");

        Id = id;
        TripId = tripId;
        UserId = userId;
        Type = type;
        Body = body.Trim();
        Ts = DateTimeOffset.UtcNow;
        CorrelationId = correlationId;
    }

    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public Guid? UserId { get; private set; }
    public ChatMessageType Type { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public DateTimeOffset Ts { get; private set; }
    public string? CorrelationId { get; private set; }
}
