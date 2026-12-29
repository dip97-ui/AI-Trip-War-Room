using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Application.Services;

public interface IRecommendationService
{
    Task<IReadOnlyList<RecommendationResponse>> RecommendAsync(Guid userId, string destination, int take = 5, CancellationToken ct = default);
}

/// <summary>
/// Hybrid recommender: content-based category affinity from the traveller's own history, blended
/// with user-to-user collaborative filtering over category vectors. Trained on the interaction rows
/// the system generates through normal use, and refreshed on read with a short cache, so new
/// interactions show up in the rail without a redeploy (PRD 6.3 acceptance criteria).
/// </summary>
public sealed class RecommendationService(
    IInteractionRepository interactions,
    IVenueRepository venues) : IRecommendationService
{
    public const double ContentWeight = 0.6;
    public const double CollaborativeWeight = 0.4;

    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(30);
    private static readonly Dictionary<string, (DateTimeOffset LoadedAt, IReadOnlyList<Interaction> Rows)> Cache = [];
    private static readonly Lock CacheLock = new();

    public async Task<IReadOnlyList<RecommendationResponse>> RecommendAsync(Guid userId, string destination, int take = 5, CancellationToken ct = default)
    {
        var catalogue = await venues.ListByDestinationAsync(destination, ct);
        if (catalogue.Count == 0) return [];

        var rows = await LoadInteractionsAsync(ct);
        var profile = BuildCategoryProfile(rows, userId);
        var peers = rows.Where(r => r.UserId != userId).ToList();

        var scored = new List<RecommendationResponse>();
        foreach (var venue in catalogue)
        {
            var contentScore = ScoreContent(profile, venue.Category);
            var collaborativeScore = ScoreCollaborative(profile, peers, venue.Category);
            var score = Math.Round((ContentWeight * contentScore) + (CollaborativeWeight * collaborativeScore), 4);

            scored.Add(new RecommendationResponse(venue.Id, venue.Name, venue.Destination, venue.Category,
                venue.PricePerPerson, score, Explain(profile, venue.Category)));
        }

        return scored
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => catalogue.First(v => v.Id == s.VenueId).Rating)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(take, 1, 20))
            .ToList();
    }

    internal static Dictionary<string, double> BuildCategoryProfile(IReadOnlyList<Interaction> rows, Guid userId)
    {
        var mine = rows.Where(r => r.UserId == userId && r.Liked).ToList();
        if (mine.Count == 0) return [];

        var totals = mine.GroupBy(r => r.Category, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (double)g.Count(), StringComparer.OrdinalIgnoreCase);
        var max = totals.Values.Max();

        return totals.ToDictionary(kv => kv.Key, kv => kv.Value / max, StringComparer.OrdinalIgnoreCase);
    }

    private static double ScoreContent(IReadOnlyDictionary<string, double> profile, string category) =>
        profile.TryGetValue(category, out var affinity) ? affinity : 0d;

    /// <summary>Cosine similarity between the traveller's category vector and each peer's, weighted by what the peer liked.</summary>
    private static double ScoreCollaborative(IReadOnlyDictionary<string, double> profile, IReadOnlyList<Interaction> peers, string category)
    {
        if (profile.Count == 0 || peers.Count == 0) return 0d;

        var score = 0d;
        var normaliser = 0d;

        foreach (var peer in peers.GroupBy(p => p.UserId))
        {
            var peerProfile = peer.Where(p => p.Liked)
                .GroupBy(p => p.Category, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => (double)g.Count(), StringComparer.OrdinalIgnoreCase);

            if (peerProfile.Count == 0) continue;

            var similarity = Cosine(profile, peerProfile);
            normaliser += similarity;

            if (peerProfile.TryGetValue(category, out var peerAffinity))
            {
                score += similarity * Math.Min(1, peerAffinity / 3d);
            }
        }

        return normaliser <= 0 ? 0d : Math.Clamp(score / normaliser, 0, 1);
    }

    private static double Cosine(IReadOnlyDictionary<string, double> a, IReadOnlyDictionary<string, double> b)
    {
        var dot = 0d;
        foreach (var (key, value) in a)
        {
            if (b.TryGetValue(key, out var other)) dot += value * other;
        }

        var magA = Math.Sqrt(a.Values.Sum(v => v * v));
        var magB = Math.Sqrt(b.Values.Sum(v => v * v));
        return magA == 0 || magB == 0 ? 0d : dot / (magA * magB);
    }

    private static string Explain(IReadOnlyDictionary<string, double> profile, string category)
    {
        if (profile.Count == 0) return "Popular in this destination";
        if (profile.TryGetValue(category, out var affinity) && affinity >= 0.5)
            return $"Matches the {category} options you have saved before";
        return "Similar travellers in your groups picked this";
    }

    private async Task<IReadOnlyList<Interaction>> LoadInteractionsAsync(CancellationToken ct)
    {
        lock (CacheLock)
        {
            if (Cache.TryGetValue("all", out var cached) && DateTimeOffset.UtcNow - cached.LoadedAt < CacheLifetime)
            {
                return cached.Rows;
            }
        }

        var rows = await interactions.ListAllAsync(5000, ct);
        lock (CacheLock)
        {
            Cache["all"] = (DateTimeOffset.UtcNow, rows);
        }
        return rows;
    }

    internal static void InvalidateCache()
    {
        lock (CacheLock) Cache.Clear();
    }
}
