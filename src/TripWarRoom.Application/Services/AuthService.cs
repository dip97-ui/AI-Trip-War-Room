using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Mapping;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Enums;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Application.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default);
    Task<UserResponse> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default);
    Task<UserResponse> ChangeRoleAsync(Guid userId, UserRole role, CancellationToken ct = default);
}

public sealed class AuthService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher hasher,
    ITokenService tokens,
    IUnitOfWork unitOfWork) : IAuthService
{
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(14);

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
            throw new ValidationFailedException("A valid email address is required.");
        if (request.Password is null || request.Password.Length < 8)
            throw new ValidationFailedException("Passwords must be at least 8 characters.");
        if (!request.Password.Any(char.IsDigit) || !request.Password.Any(char.IsLetter))
            throw new ValidationFailedException("Passwords must contain at least one letter and one digit.");

        var email = User.Normalise(request.Email);
        if (await users.GetByEmailAsync(email, ct) is not null)
            throw new ValidationFailedException("An account with that email already exists.");

        // Public sign-up can only create Viewers and Planners; Leader and Admin are granted by an Admin.
        var role = request.Role is UserRole.Planner ? UserRole.Planner : UserRole.Viewer;

        var user = new User(Guid.NewGuid(), email, request.DisplayName, hasher.Hash(request.Password), role, request.BudgetCeiling ?? 0m);
        if (request.DietaryTags is { Count: > 0 }) user.SetDietaryTags(request.DietaryTags);

        await users.AddAsync(user, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return await IssueAsync(user, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await users.GetByEmailAsync(User.Normalise(request.Email ?? string.Empty), ct);
        if (user is null || !hasher.Verify(request.Password ?? string.Empty, user.PasswordHash))
            throw new ForbiddenActionException("Email or password is incorrect.");

        return await IssueAsync(user, ct);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            throw new ValidationFailedException("A refresh token is required.");

        var hash = tokens.HashRefreshToken(request.RefreshToken);
        var stored = await refreshTokens.GetAsync(hash, ct);
        if (stored is null || !stored.IsActive)
            throw new ForbiddenActionException("That refresh token is no longer valid. Sign in again.");

        var user = await users.GetByIdAsync(stored.UserId, ct)
            ?? throw new ForbiddenActionException("That refresh token is no longer valid. Sign in again.");

        stored.RevokedAt = DateTimeOffset.UtcNow;
        return await IssueAsync(user, ct);
    }

    public async Task<UserResponse> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new NotFoundException("User not found.");
        if (request.BudgetCeiling is { } ceiling) user.SetBudgetCeiling(ceiling);
        if (request.DietaryTags is not null) user.SetDietaryTags(request.DietaryTags);
        await unitOfWork.SaveChangesAsync(ct);
        return user.ToResponse();
    }

    public async Task<UserResponse> ChangeRoleAsync(Guid userId, UserRole role, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new NotFoundException("User not found.");
        user.ChangeRole(role);
        await unitOfWork.SaveChangesAsync(ct);
        return user.ToResponse();
    }

    private async Task<AuthResponse> IssueAsync(User user, CancellationToken ct)
    {
        var (accessToken, expiresIn) = tokens.CreateAccessToken(user);
        var refresh = tokens.CreateRefreshToken();

        await refreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokens.HashRefreshToken(refresh),
            ExpiresAt = DateTimeOffset.UtcNow.Add(RefreshLifetime)
        }, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new AuthResponse(accessToken, refresh, expiresIn, user.ToResponse());
    }
}
