namespace TripWarRoom.Domain.Services;

/// <summary>
/// The documented tag vocabulary. Venue uploads and traveller preference profiles are validated
/// against this list so the constraint matcher never compares against free-form strings.
/// </summary>
public static class DietaryTagVocabulary
{
    private static readonly string[] Tags =
    [
        "vegetarian", "vegan", "halal", "kosher", "gluten-free", "dairy-free", "nut-free", "pescatarian"
    ];

    private static readonly HashSet<string> Known = new(Tags, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> All => Tags;

    public static bool IsKnown(string tag) => Known.Contains(tag.Trim());

    public static string Describe() => string.Join(", ", Tags);
}
