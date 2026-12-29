using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Application.Services;
using TripWarRoom.Domain.Enums;

namespace TripWarRoom.Api.Controllers;

[Route("api/v1/auth")]
public sealed class AuthController(IAuthService auth) : BaseApiController
{
    /// <summary>Creates a Viewer or Planner account. Leader and Admin are granted by an Admin.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct)
    {
        var response = await auth.RegisterAsync(request, ct);
        return Created(string.Empty, response);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await auth.LoginAsync(request, ct));

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct) =>
        Ok(await auth.RefreshAsync(request, ct));

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserResponse>> Me(CancellationToken ct) =>
        Ok(await auth.UpdateProfileAsync(CurrentUserId, new UpdateProfileRequest(null, null), ct));

    /// <summary>Updates the traveller's declared budget ceiling and dietary constraints.</summary>
    [HttpPatch("me")]
    [Authorize]
    public async Task<ActionResult<UserResponse>> UpdateProfile(UpdateProfileRequest request, CancellationToken ct) =>
        Ok(await auth.UpdateProfileAsync(CurrentUserId, request, ct));

    /// <summary>Admin-only role change, used to promote a Planner to Leader.</summary>
    [HttpPatch("users/{userId:guid}/role")]
    [Authorize(Policy = "Admin")]
    public async Task<ActionResult<UserResponse>> ChangeRole(Guid userId, [FromBody] UserRole role, CancellationToken ct) =>
        Ok(await auth.ChangeRoleAsync(userId, role, ct));
}
