using Microsoft.EntityFrameworkCore;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Infrastructure.Persistence;

public class TripWarRoomDbContext(DbContextOptions<TripWarRoomDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripParticipant> TripParticipants => Set<TripParticipant>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<ItineraryItem> ItineraryItems => Set<ItineraryItem>();
    public DbSet<Vote> Votes => Set<Vote>();
    public DbSet<VoteBallot> VoteBallots => Set<VoteBallot>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<Interaction> Interactions => Set<Interaction>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<RoomPresenceEvent> RoomPresenceEvents => Set<RoomPresenceEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TripWarRoomDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
