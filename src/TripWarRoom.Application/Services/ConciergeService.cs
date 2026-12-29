using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Models;

namespace TripWarRoom.Application.Services;

public interface IConciergeService
{
    Task<AskConciergeResponse> AskAsync(Guid tripId, Guid userId, AskConciergeRequest request, CancellationToken ct = default);
}

/// <summary>
/// The AI Concierge. Order of operations matters and is deliberate: parse the question, filter the
/// authored venue dataset through the hard constraints, rank what survives, and only then let the
/// answer generator speak - with the surviving venue records as its only permitted source.
/// </summary>
public sealed class ConciergeService(
    ITripRepository trips,
    IUserRepository users,
    IVenueRepository venues,
    IItineraryItemRepository items,
    IChatMessageRepository chat,
    IInteractionRepository interactions,
    IConciergeAnswerGenerator generator,
    ITripEventPublisher publisher,
    IUnitOfWork unitOfWork) : IConciergeService
{
    public async Task<AskConciergeResponse> AskAsync(Guid tripId, Guid userId, AskConciergeRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
            throw new ValidationFailedException("Ask the concierge a question first.");
        if (request.Question.Length > 500)
            throw new ValidationFailedException("Keep concierge questions under 500 characters.");

        var (trip, user, _) = await TripAccess.ResolveAsync(trips, users, tripId, userId, ct);

        var participantIds = trip.Participants.Select(p => p.UserId).ToArray();
        var participants = await users.ListAsync(participantIds, ct);
        var groupDietaryTags = participants.SelectMany(p => p.DietaryTags).Distinct().ToList();

        var parsed = ConciergeQuestionParser.Parse(request.Question, user, trip, groupDietaryTags);

        Venue? anchorVenue = null;
        ItineraryItem? anchorItem = null;
        if (request.AnchorItemId is { } anchorId)
        {
            anchorItem = await items.GetByIdAsync(anchorId, ct)
                ?? throw new NotFoundException("The anchor itinerary item was not found.");
            if (anchorItem.TripId != tripId) throw new ValidationFailedException("The anchor item belongs to another trip.");
            anchorVenue = await venues.GetByIdAsync(anchorItem.VenueId, ct);
        }

        var constraints = parsed.Request with
        {
            AnchorLat = anchorVenue?.Lat,
            AnchorLng = anchorVenue?.Lng,
            SlotStart = parsed.Request.SlotStart ?? anchorItem?.StartTime,
            SlotEnd = parsed.Request.SlotEnd ?? anchorItem?.EndTime
        };

        var catalogue = await venues.ListByDestinationAsync(trip.Destination, ct);
        var match = Domain.Services.ConstraintMatcher.Match(constraints, catalogue);

        var context = new ConciergeContext(
            request.Question,
            trip.Destination,
            match.Valid,
            match.Rejected,
            constraints,
            anchorVenue is null ? null : $"{anchorVenue.Name} ({anchorItem!.StartTime:HH\\:mm}-{anchorItem.EndTime:HH\\:mm}, day {anchorItem.DayIndex + 1})");

        var grounded = await generator.ComposeAsync(context, ct);

        // Groundedness guard: a cited venue must exist in the authored dataset, and the suggested
        // venue must be one of the constraint-valid candidates. Otherwise we fall back to the
        // deterministic template rather than shipping an ungrounded answer.
        var validIds = match.Valid.Select(v => v.Venue.Id).ToHashSet();
        var citedIds = grounded.SourceEvents
            .Select(id => Guid.TryParse(id.Replace("venue_", string.Empty, StringComparison.OrdinalIgnoreCase), out var parsedId) ? parsedId : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        if (citedIds.Count == 0 || citedIds.Any(id => !validIds.Contains(id)))
        {
            grounded = GroundedAnswerTemplates.Compose(context);
        }

        var suggested = match.Valid.FirstOrDefault();
        var sourceEvents = grounded.SourceEvents.Count > 0
            ? grounded.SourceEvents
            : match.Valid.Take(3).Select(v => $"venue_{v.Venue.Id}").ToList();

        await chat.AddAsync(new ChatMessage(Guid.NewGuid(), tripId, userId, ChatMessageType.Chat, request.Question), ct);
        var answer = await PersistAnswerAsync(tripId, grounded.Answer, ct);

        if (suggested is not null)
        {
            await interactions.AddAsync(new Interaction(Guid.NewGuid(), userId, tripId, trip.Destination,
                suggested.Venue.Category, true, suggested.Venue.Id), ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        var response = new AskConciergeResponse(
            grounded.Answer,
            suggested?.Venue.Id,
            sourceEvents,
            new AppliedConstraints(
                constraints.BudgetCeiling,
                constraints.RequiredDietaryTags?.ToList() ?? [],
                constraints.Category,
                constraints.SlotStart,
                constraints.SlotEnd,
                constraints.AnchorLat is null ? null : constraints.RadiusKm,
                context.AnchorDescription),
            match.Valid.Take(5).Select(v => new SuggestedVenue(
                v.Venue.Id, v.Venue.Name, v.Venue.Category, v.Venue.PricePerPerson, v.Venue.DietaryTags.ToList(),
                $"{v.Venue.HoursOpen:HH\\:mm}-{v.Venue.HoursClose:HH\\:mm}", v.Venue.Rating,
                Math.Round(v.ProximityKm, 2), v.FinalScore, v.Venue.Description)).ToList(),
            match.Rejected.Take(5).Select(v => new RejectedVenue(v.Venue.Id, v.Venue.Name, v.Rejections.ToList())).ToList(),
            grounded.Generator,
            DateTimeOffset.UtcNow);

        await publisher.PublishAsync(tripId, "trip.ai.suggestion", new
        {
            question = request.Question,
            userId,
            response.Answer,
            response.SuggestedVenueId,
            response.SourceEvents,
            generatedAt = response.GeneratedAt
        }, ct);

        await publisher.PublishAsync(tripId, "trip.chat.message", answer, ct);

        return response;
    }

    private async Task<Contracts.ChatMessageResponse> PersistAnswerAsync(Guid tripId, string answer, CancellationToken ct)
    {
        var message = new ChatMessage(Guid.NewGuid(), tripId, null, ChatMessageType.AiAnswer, answer);
        await chat.AddAsync(message, ct);
        return new Contracts.ChatMessageResponse(message.Id, null, message.Type, message.Body, message.Ts);
    }
}
