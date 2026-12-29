using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public interface ITokenService
{
    (string AccessToken, int ExpiresInSeconds) CreateAccessToken(User user);
    string CreateRefreshToken();
    string HashRefreshToken(string token);
}

/// <summary>Pushes room events to every connected planner (implemented by the WebSocket gateway in the API layer).</summary>
public interface ITripEventPublisher
{
    Task PublishAsync(Guid tripId, string eventName, object payload, CancellationToken ct = default);
    IReadOnlyCollection<Guid> ConnectedParticipants(Guid tripId);
}

public interface IConciergeAnswerGenerator
{
    Task<GroundedAnswer> ComposeAsync(ConciergeContext context, CancellationToken ct = default);
}

public sealed record GroundedAnswer(string Answer, IReadOnlyList<string> SourceEvents, string Generator);

/// <summary>Everything the answer generator is allowed to know. It never sees the database, only retrieved venues.</summary>
public sealed record ConciergeContext(
    string Question,
    string Destination,
    IReadOnlyList<Domain.Models.VenueEvaluation> ValidCandidates,
    IReadOnlyList<Domain.Models.VenueEvaluation> RejectedCandidates,
    Domain.Models.SuggestionRequest Constraints,
    string? AnchorDescription);
