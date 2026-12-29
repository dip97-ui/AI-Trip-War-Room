using System.Text;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Domain.Models;

namespace TripWarRoom.Application.Services;

/// <summary>
/// The deterministic, zero-hallucination answer writer. It only ever restates fields that came out of
/// the venue records it was handed, which is what makes the groundedness test meaningful: every
/// number in the sentence can be traced back to a source event.
/// </summary>
public static class GroundedAnswerTemplates
{
    public const string GeneratorName = "deterministic-grounded-template";

    public static GroundedAnswer Compose(ConciergeContext context)
    {
        var constraints = DescribeConstraints(context.Constraints);
        var anchor = context.AnchorDescription is null ? string.Empty : $" near {context.AnchorDescription}";

        if (context.ValidCandidates.Count == 0)
        {
            var sb = new StringBuilder();
            sb.Append($"Nothing in the {context.Destination} dataset meets every constraint you set");
            if (constraints.Count > 0) sb.Append($" ({string.Join("; ", constraints)})");
            sb.Append(". ");

            foreach (var rejected in context.RejectedCandidates.Take(3))
            {
                sb.Append($"{rejected.Venue.Name} misses because it {string.Join(" and ", rejected.Rejections)}. ");
            }

            sb.Append("I have not suggested a venue rather than invent one. Loosen a constraint and I will search again.");
            return new GroundedAnswer(sb.ToString().Trim(), [], GeneratorName);
        }

        var picks = context.ValidCandidates.Take(3).ToList();
        var text = new StringBuilder();

        foreach (var pick in picks)
        {
            var venue = pick.Venue;
            var distance = pick.ProximityKm > 0 ? $", {FormatWalk(pick.ProximityKm)} from the anchor" : string.Empty;
            var diet = venue.DietaryTags.Count > 0 ? $" Tagged {string.Join(", ", venue.DietaryTags)}." : string.Empty;

            text.Append($"{venue.Name} is a {venue.Category} option at {venue.PricePerPerson:0.##} per person{anchor}{distance}. ");
            text.Append($"It is open {venue.HoursOpen:HH\\:mm}-{venue.HoursClose:HH\\:mm} and rated {venue.Rating:0.#} of 5.{diet} ");
        }

        if (constraints.Count > 0)
        {
            text.Append($"All of these satisfy your constraints: {string.Join("; ", constraints)}. ");
        }

        var top = picks[0];
        text.Append($"Start with {top.Venue.Name} ({top.Venue.Description})");

        return new GroundedAnswer(
            text.ToString().Trim(),
            picks.Select(p => $"venue_{p.Venue.Id}").ToList(),
            GeneratorName);
    }

    private static string FormatWalk(double km) => km < 1
        ? $"a {Math.Round(km * 1000 / 80):0}-minute walk"
        : $"{km:0.0} km away";

    private static List<string> DescribeConstraints(SuggestionRequest request)
    {
        var described = new List<string>();

        if (request.Category is { Length: > 0 }) described.Add($"{request.Category} only");
        if (request.BudgetCeiling is { } ceiling) described.Add($"at or under {ceiling:0.##} per person");
        if (request.RequiredDietaryTags is { Count: > 0 }) described.Add($"serves {string.Join(" + ", request.RequiredDietaryTags)}");
        if (request.SlotStart is { } start && request.SlotEnd is { } end) described.Add($"open {start:HH\\:mm}-{end:HH\\:mm} with a {request.TravelBufferMinutes}-minute travel buffer");
        if (request.AnchorLat is not null) described.Add($"within {request.RadiusKm:0.##} km of the anchor");

        return described;
    }
}
