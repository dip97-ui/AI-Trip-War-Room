using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace TripWarRoom.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public abstract class BaseApiController : ControllerBase
{
    /// <summary>The authenticated user's id. The JWT is the only source; a request body cannot override it.</summary>
    protected Guid CurrentUserId =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id)
            ? id
            : throw new InvalidOperationException("The request has no authenticated user.");
}
