using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TripWarRoom.Api.Infrastructure;
using TripWarRoom.Api.Realtime;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Infrastructure;
using TripWarRoom.Infrastructure.Persistence;
using TripWarRoom.Infrastructure.Seed;

// The published Angular client sits next to the DLL, so the web root is resolved from the assembly
// location rather than the process working directory (which is wherever the app was started from).
var publishedWebRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    WebRootPath = Directory.Exists(publishedWebRoot) ? publishedWebRoot : "wwwroot"
});

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSingleton<ITripEventPublisher>(sp => sp.GetRequiredService<RoomRegistry>());
builder.Services.AddSingleton<TripSocketHandler>();

builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

// No signing key is committed to source control (PRD 14.2). In development an ephemeral key is
// generated per process; deployments must set Jwt__SigningKey in the environment.
var signingKey = builder.Configuration["Jwt:SigningKey"];
if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
{
    signingKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
}

// The issuing service and the validation parameters must share one key. In development that key is
// generated per process, so it is resolved once here rather than read twice from configuration.
builder.Services.AddSingleton<ITokenService>(new TripWarRoom.Infrastructure.Security.JwtTokenService(
    new TripWarRoom.Infrastructure.Security.JwtOptions
    {
        Issuer = builder.Configuration["Jwt:Issuer"] ?? "trip-war-room",
        Audience = builder.Configuration["Jwt:Audience"] ?? "trip-war-room-client",
        SigningKey = signingKey,
        AccessTokenMinutes = int.TryParse(builder.Configuration["Jwt:AccessTokenMinutes"], out var accessMinutes) ? accessMinutes : 60
    }));


builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "trip-war-room",
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "trip-war-room-client",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/ws"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Planner", policy => policy.RequireRole("Planner", "Leader", "Admin"));
    options.AddPolicy("Leader", policy => policy.RequireRole("Leader", "Admin"));
    options.AddPolicy("Admin", policy => policy.RequireRole("Admin"));
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("client", policy => policy
        .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:4200"])
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials());
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddHealthChecks();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TripWarRoomDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await db.Database.EnsureCreatedAsync();
    await VenueDatasetSeeder.SeedAsync(db, logger);
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseSwagger();
app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "AI Trip War Room API v1"));

app.UseCors("client");
app.UseAuthentication();
app.UseAuthorization();

app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

app.MapControllers();
app.MapHealthChecks("/health");

// The built Angular client is served from wwwroot when it has been published there, so a demo is one
// process and one URL. API routes are registered first and therefore win; anything else falls back to
// the client's index.html so a deep link such as /trips/<id> survives a refresh.
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("{*path:nonfile}", "index.html");
app.Map("/ws/trips/{tripId:guid}", async (HttpContext context, Guid tripId, TripSocketHandler handler) =>
    await handler.HandleAsync(context, tripId));

app.Run();


/// <summary>Exposed so the integration test host can boot the real application.</summary>
public partial class Program;
