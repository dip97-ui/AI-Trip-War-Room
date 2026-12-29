using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Application.Contracts;

public sealed record RegisterRequest(string Email, string DisplayName, string Password, UserRole? Role, decimal? BudgetCeiling, IReadOnlyList<string>? DietaryTags);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record UserResponse(Guid Id, string Email, string DisplayName, UserRole Role, decimal BudgetCeiling, IReadOnlyList<string> DietaryTags);

public sealed record AuthResponse(string AccessToken, string RefreshToken, int ExpiresInSeconds, UserResponse User);

public sealed record UpdateProfileRequest(decimal? BudgetCeiling, IReadOnlyList<string>? DietaryTags);
