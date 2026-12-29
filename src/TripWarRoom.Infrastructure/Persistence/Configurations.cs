using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Domain.Entities;

namespace TripWarRoom.Infrastructure.Persistence;

internal static class JsonColumns
{
    public static readonly ValueConverter<List<string>, string> StringList = new(
        value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
        value => JsonSerializer.Deserialize<List<string>>(value, (JsonSerializerOptions?)null) ?? new List<string>());

    public static readonly ValueComparer<List<string>> StringListComparer = new(
        (left, right) => left != null && right != null && left.SequenceEqual(right),
        value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode(StringComparison.Ordinal))),
        value => value.ToList());

    public static readonly ValueConverter<List<Guid>, string> GuidList = new(
        value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
        value => JsonSerializer.Deserialize<List<Guid>>(value, (JsonSerializerOptions?)null) ?? new List<Guid>());

    public static readonly ValueComparer<List<Guid>> GuidListComparer = new(
        (left, right) => left != null && right != null && left.SequenceEqual(right),
        value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
        value => value.ToList());
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Email).HasMaxLength(320).IsRequired();
        builder.HasIndex(u => u.Email).IsUnique();
        builder.Property(u => u.DisplayName).HasMaxLength(120).IsRequired();
        builder.Property(u => u.PasswordHash).HasMaxLength(400).IsRequired();
        builder.Property(u => u.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(u => u.BudgetCeiling).HasPrecision(10, 2);
        builder.Property(u => u.DietaryTags)
            .HasConversion(JsonColumns.StringList, JsonColumns.StringListComparer)
            .HasColumnName("dietary_tags")
            .HasMaxLength(400);
        builder.Property(u => u.CreatedAt).IsRequired();
    }
}

public sealed class TripConfiguration : IEntityTypeConfiguration<Trip>
{
    public void Configure(EntityTypeBuilder<Trip> builder)
    {
        builder.ToTable("trips");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Destination).HasMaxLength(120).IsRequired();
        builder.Property(t => t.TotalBudget).HasPrecision(12, 2);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(t => t.InviteCode).HasMaxLength(16).IsRequired();
        builder.HasIndex(t => t.InviteCode).IsUnique();
        builder.Property(t => t.StartDate).IsRequired();
        builder.Property(t => t.EndDate).IsRequired();
        builder.Property(t => t.CreatedAt).IsRequired();

        builder.HasMany(t => t.Participants)
            .WithOne()
            .HasForeignKey(p => p.TripId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Participants).UsePropertyAccessMode(PropertyAccessMode.Property);
    }
}

public sealed class TripParticipantConfiguration : IEntityTypeConfiguration<TripParticipant>
{
    public void Configure(EntityTypeBuilder<TripParticipant> builder)
    {
        builder.ToTable("trip_participants");
        builder.HasKey(p => new { p.TripId, p.UserId });
        builder.Property(p => p.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(p => p.JoinedAt).IsRequired();
        builder.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class VenueConfiguration : IEntityTypeConfiguration<Venue>
{
    public void Configure(EntityTypeBuilder<Venue> builder)
    {
        builder.ToTable("venue_metadata");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Destination).HasMaxLength(120).IsRequired();
        builder.Property(v => v.Name).HasMaxLength(160).IsRequired();
        builder.Property(v => v.Category).HasMaxLength(40).IsRequired();
        builder.Property(v => v.PricePerPerson).HasPrecision(10, 2);
        builder.Property(v => v.Description).HasMaxLength(600);
        builder.Property(v => v.DietaryTags)
            .HasConversion(JsonColumns.StringList, JsonColumns.StringListComparer)
            .HasColumnName("dietary_tags")
            .HasMaxLength(400);
        builder.HasIndex(v => new { v.Destination, v.Category });
        builder.HasIndex(v => new { v.Destination, v.Lat, v.Lng });
    }
}

public sealed class ItineraryItemConfiguration : IEntityTypeConfiguration<ItineraryItem>
{
    public void Configure(EntityTypeBuilder<ItineraryItem> builder)
    {
        builder.ToTable("itinerary_items");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.LifecycleStage).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(i => i.PositionVersion).IsConcurrencyToken().IsRequired();
        builder.Property(i => i.CreatedAt).IsRequired();
        builder.HasIndex(i => new { i.TripId, i.DayIndex });
        builder.HasOne<Trip>().WithMany().HasForeignKey(i => i.TripId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Venue>().WithMany().HasForeignKey(i => i.VenueId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class VoteConfiguration : IEntityTypeConfiguration<Vote>
{
    public void Configure(EntityTypeBuilder<Vote> builder)
    {
        builder.ToTable("votes");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(v => v.CandidateItemIds)
            .HasConversion(JsonColumns.GuidList, JsonColumns.GuidListComparer)
            .HasColumnName("candidate_item_ids")
            .HasMaxLength(2000);
        builder.HasIndex(v => new { v.TripId, v.Status });
        builder.HasMany(v => v.Ballots).WithOne().HasForeignKey(b => b.VoteId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(v => v.Ballots).UsePropertyAccessMode(PropertyAccessMode.Property);
    }
}

public sealed class VoteBallotConfiguration : IEntityTypeConfiguration<VoteBallot>
{
    public void Configure(EntityTypeBuilder<VoteBallot> builder)
    {
        builder.ToTable("item_votes");
        builder.HasKey(b => new { b.VoteId, b.UserId });
        builder.Property(b => b.CastAt).IsRequired();
    }
}

public sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("chat_messages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(m => m.Body).HasMaxLength(2000).IsRequired();
        builder.Property(m => m.CorrelationId).HasMaxLength(64);
        builder.HasIndex(m => new { m.TripId, m.Ts });
    }
}

public sealed class InteractionConfiguration : IEntityTypeConfiguration<Interaction>
{
    public void Configure(EntityTypeBuilder<Interaction> builder)
    {
        builder.ToTable("interactions");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Destination).HasMaxLength(120).IsRequired();
        builder.Property(i => i.Category).HasMaxLength(40).IsRequired();
        builder.HasIndex(i => new { i.UserId, i.CreatedAt });
        builder.HasIndex(i => new { i.Destination, i.Category });
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.TokenHash).HasMaxLength(200).IsRequired();
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.Ignore(t => t.IsActive);
    }
}

public sealed class RoomPresenceEventConfiguration : IEntityTypeConfiguration<RoomPresenceEvent>
{
    public void Configure(EntityTypeBuilder<RoomPresenceEvent> builder)
    {
        builder.ToTable("room_presence_events");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Ts).IsRequired();
        builder.HasIndex(p => new { p.TripId, p.Ts });
    }
}
