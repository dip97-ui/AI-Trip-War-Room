using System.Diagnostics;
using System.Text.Json;
using TripWarRoom.Domain.Exceptions;

namespace TripWarRoom.Api.Infrastructure;

/// <summary>Adds a correlation id to every request and echoes it back, so a board session can be traced through the logs.</summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers.TryGetValue(HeaderName, out var supplied) && !string.IsNullOrWhiteSpace(supplied)
            ? supplied.ToString()
            : Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");

        context.Items[HeaderName] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using (logger.BeginScope(new Dictionary<string, object> { ["correlationId"] = correlationId }))
        {
            await next(context);
        }
    }
}

/// <summary>Maps domain rule violations onto the HTTP status codes the API contract promises.</summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            var (status, title) = ex switch
            {
                ValidationFailedException => (StatusCodes.Status400BadRequest, "Validation failed"),
                PositionVersionConflictException => (StatusCodes.Status409Conflict, "Stale position version"),
                ConcurrentUpdateException => (StatusCodes.Status409Conflict, "Concurrent update"),
                IllegalStageTransitionException => (StatusCodes.Status409Conflict, "Illegal board transition"),
                ForbiddenActionException => (StatusCodes.Status403Forbidden, "Forbidden"),
                NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
                _ => (StatusCodes.Status500InternalServerError, "Unexpected error")
            };

            if (status >= 500)
            {
                logger.LogError(ex, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
            }
            else
            {
                logger.LogInformation("Handled {Type} on {Method} {Path}: {Message}",
                    ex.GetType().Name, context.Request.Method, context.Request.Path, ex.Message);
            }

            if (context.Response.HasStarted) return;

            context.Response.Clear();
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";

            var payload = new
            {
                type = $"https://httpstatuses.io/{status}",
                title,
                status,
                detail = status >= 500 ? "The server could not complete the request." : ex.Message,
                correlationId = context.Items[CorrelationIdMiddleware.HeaderName]?.ToString(),
                currentVersion = ex is PositionVersionConflictException conflict ? conflict.CurrentVersion : (int?)null,
                itemId = ex is PositionVersionConflictException versionConflict ? versionConflict.ItemId : (Guid?)null
            };

            await context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            }));
        }
    }
}
