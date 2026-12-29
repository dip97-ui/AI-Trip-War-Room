using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Services;
using TripWarRoom.Infrastructure.Persistence;
using TripWarRoom.Infrastructure.Security;

namespace TripWarRoom.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Wires the persistence and security adapters. SQL Server is the deployment provider; SQLite is
    /// used for the zero-dependency local run and the automated test suite, selected by
    /// <c>Database:Provider</c> so the same code runs on both.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration["Database:Provider"] ?? "Sqlite";

        services.AddDbContext<TripWarRoomDbContext>(options =>
        {
            if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlServer(configuration.GetConnectionString("SqlServer"),
                    sql => sql.EnableRetryOnFailure(3));
            }
            else
            {
                options.UseSqlite(configuration.GetConnectionString("Sqlite") ?? "Data Source=trip-war-room.db");
            }
        });

        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ITripRepository, TripRepository>();
        services.AddScoped<IItineraryItemRepository, ItineraryItemRepository>();
        services.AddScoped<IVenueRepository, VenueRepository>();
        services.AddScoped<IChatMessageRepository, ChatMessageRepository>();
        services.AddScoped<IVoteRepository, VoteRepository>();
        services.AddScoped<IInteractionRepository, InteractionRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IPresenceRepository, PresenceRepository>();

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenService>(sp =>
        {
            var options = new JwtOptions
            {
                Issuer = configuration["Jwt:Issuer"] ?? "trip-war-room",
                Audience = configuration["Jwt:Audience"] ?? "trip-war-room-client",
                SigningKey = configuration["Jwt:SigningKey"] ?? string.Empty,
                AccessTokenMinutes = int.TryParse(configuration["Jwt:AccessTokenMinutes"], out var minutes) ? minutes : 60
            };
            return new JwtTokenService(options);
        });

        services.AddSingleton<IConciergeAnswerGenerator, DeterministicAnswerGenerator>();

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITripService, TripService>();
        services.AddScoped<IBoardService, BoardService>();
        services.AddScoped<IVoteService, VoteService>();
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<IConciergeService, ConciergeService>();
        services.AddScoped<IRecommendationService, RecommendationService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<IVenueAdminService, VenueAdminService>();

        return services;
    }
}
