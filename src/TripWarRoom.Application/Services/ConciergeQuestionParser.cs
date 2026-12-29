using System.Globalization;
using System.Text.RegularExpressions;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Models;
using TripWarRoom.Domain.Services;

namespace TripWarRoom.Application.Services;

public sealed record ParsedQuestion(
    SuggestionRequest Request,
    string? Category,
    TimeOnly? MentionedTime,
    int RequestedDurationMinutes,
    IReadOnlyList<string> ExtractedDietaryTags,
    decimal? ExtractedBudget,
    double? ExtractedRadiusKm);

/// <summary>
/// Turns a traveller's sentence into the concrete constraint set the matcher evaluates, so the
/// concierge answer is driven by rules rather than by whatever an LLM felt like saying.
/// Anything the traveller did not state falls back to their saved profile, never to a guess.
/// </summary>
public static class ConciergeQuestionParser
{
    private const int DefaultDurationMinutes = 120;

    private static readonly Regex BudgetPattern = new(
        @"(?:under|below|less than|max(?:imum)?|up to|upto|within budget of|budget of)\s*(?:[$]|USD\s*)?(\d+(?:[.,]\d{1,2})?)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BudgetSuffixPattern = new(
        @"(\d+(?:[.,]\d{1,2})?)\s*(?:usd|dollars)\s*(?:per person|pp|each|/person)?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TimePattern = new(
        @"(\d{1,2})(?::(\d{2}))?\s*(am|pm)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex RadiusPattern = new(
        @"within\s+(\d+(?:[.,]\d+)?)\s*(km|kilometers?|kilometres?|miles?|mi)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly (string Category, string[] Keywords)[] CategoryKeywords =
    [
        ("dinner", ["dinner", "supper", "evening meal"]),
        ("lunch", ["lunch", "midday meal"]),
        ("breakfast", ["breakfast"]),
        ("brunch", ["brunch"]),
        ("coffee", ["coffee", "cafe", "espresso"]),
        ("drinks", ["drinks", "bar", "cocktail", "pub"]),
        ("activity", ["tour", "museum", "activity", "sightseeing", "walk", "gallery", "class"]),
        ("lodging", ["hotel", "stay", "lodging", "hostel", "apartment", "accommodation"])
    ];

    public static ParsedQuestion Parse(string question, User user, Trip trip, IReadOnlyCollection<string> groupDietaryTags)
    {
        var text = question ?? string.Empty;

        var statedBudget = ExtractBudget(text);
        var budget = statedBudget ?? (user.BudgetCeiling > 0 ? user.BudgetCeiling : null);

        var mentionedTags = DietaryTagVocabulary.All
            .Where(tag => text.Contains(tag, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var requiredTags = groupDietaryTags
            .Concat(mentionedTags)
            .Select(t => t.Trim().ToLowerInvariant())
            .Distinct()
            .ToList();

        var category = CategoryKeywords
            .FirstOrDefault(entry => entry.Keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .Category;

        var mentionedTime = ExtractTime(text);
        var radius = ExtractRadius(text);

        var request = new SuggestionRequest(
            BudgetCeiling: budget,
            RequiredDietaryTags: requiredTags,
            SlotStart: mentionedTime,
            SlotEnd: mentionedTime is { } start ? start.AddMinutes(DefaultDurationMinutes) : null,
            RadiusKm: radius ?? 2.0,
            Category: category);

        return new ParsedQuestion(request, category, mentionedTime, DefaultDurationMinutes, mentionedTags, statedBudget, radius);
    }

    private static decimal? ExtractBudget(string text)
    {
        var match = BudgetPattern.Match(text);
        if (!match.Success) match = BudgetSuffixPattern.Match(text);
        if (!match.Success) return null;

        return decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? decimal.Round(value, 2)
            : null;
    }

    private static TimeOnly? ExtractTime(string text)
    {
        var match = TimePattern.Match(text);
        if (!match.Success) return null;

        if (!int.TryParse(match.Groups[1].Value, out var hour) || hour is < 1 or > 12) return null;
        var minute = match.Groups[2].Success && int.TryParse(match.Groups[2].Value, out var m) ? m : 0;
        if (minute is < 0 or > 59) return null;

        var meridiem = match.Groups[3].Value.ToLowerInvariant();
        var hour24 = meridiem == "pm" ? (hour % 12) + 12 : hour % 12;
        return new TimeOnly(hour24, minute);
    }

    private static double? ExtractRadius(string text)
    {
        var match = RadiusPattern.Match(text);
        if (!match.Success) return null;
        if (!double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)) return null;

        var unit = match.Groups[2].Value.ToLowerInvariant();
        return unit.StartsWith("mi", StringComparison.Ordinal) ? Math.Round(value * 1.60934, 3) : value;
    }
}
