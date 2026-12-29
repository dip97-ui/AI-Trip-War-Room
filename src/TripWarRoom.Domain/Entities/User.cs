using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Domain.Entities;

public class User
{
    private User() { }

    public User(Guid id, string email, string displayName, string passwordHash, UserRole role, decimal budgetCeiling)
    {
        Id = id;
        Email = Normalise(email);
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? throw new ValidationFailedException("Display name is required.") : displayName.Trim();
        PasswordHash = passwordHash;
        Role = role;
        BudgetCeiling = budgetCeiling;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }

    /// <summary>Declared per-person spend ceiling. Zero means "no ceiling declared".</summary>
    public decimal BudgetCeiling { get; private set; }

    /// <summary>Declared dietary constraints, validated against <see cref="Services.DietaryTagVocabulary"/>.</summary>
    public List<string> DietaryTags { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }

    public void SetDietaryTags(IEnumerable<string> tags)
    {
        DietaryTags.Clear();
        foreach (var tag in tags.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct())
        {
            if (!Services.DietaryTagVocabulary.IsKnown(tag))
            {
                throw new ValidationFailedException($"Unknown dietary tag '{tag}'. Allowed: {Services.DietaryTagVocabulary.Describe()}.");
            }
            DietaryTags.Add(tag);
        }
    }

    public void SetBudgetCeiling(decimal ceiling)
    {
        if (ceiling < 0) throw new ValidationFailedException("Budget ceiling cannot be negative.");
        BudgetCeiling = decimal.Round(ceiling, 2, MidpointRounding.AwayFromZero);
    }

    public void ChangeRole(UserRole role) => Role = role;

    public void SetPasswordHash(string hash) => PasswordHash = hash;

    public static string Normalise(string email) => email.Trim().ToLowerInvariant();
}
