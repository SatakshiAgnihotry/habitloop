using HabitLoop.Shared.Events;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.Shared.Persistence;

/// <summary>
/// Idempotency marker: one row per event a service has handled (docs/contracts/events.md §5).
/// Insert it in the SAME SaveChanges as the change itself; if the event arrives again, skip it.
/// </summary>
public sealed class ProcessedEvent
{
    public Guid EventId { get; set; }
    public required string EventType { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }

    public static ProcessedEvent For(EventEnvelope envelope, DateTimeOffset now) =>
        new() { EventId = envelope.EventId, EventType = envelope.Type, ProcessedAt = now };
}

public static class ProcessedEventModel
{
    /// <summary>Maps table <c>processed_events(event_id PK, event_type varchar(64), processed_at)</c>.</summary>
    public static ModelBuilder AddProcessedEvents(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProcessedEvent>(e =>
        {
            e.ToTable("processed_events");
            e.HasKey(p => p.EventId);
            e.Property(p => p.EventType).HasMaxLength(64).IsRequired();
        });
        return modelBuilder;
    }

    public static Task<bool> IsProcessedAsync(this DbSet<ProcessedEvent> set, Guid eventId, CancellationToken ct) =>
        set.AnyAsync(p => p.EventId == eventId, ct);
}
