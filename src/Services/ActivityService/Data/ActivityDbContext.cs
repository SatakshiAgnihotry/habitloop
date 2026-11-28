using HabitLoop.ActivityService.Domain;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.ActivityService.Data;

/// <summary>EF Core context for <c>activity_db</c> (schema frozen in docs/contracts/database.md).</summary>
public sealed class ActivityDbContext(DbContextOptions<ActivityDbContext> options) : DbContext(options)
{
    public DbSet<Habit> Habits => Set<Habit>();
    public DbSet<ActivityLog> Logs => Set<ActivityLog>();
    public DbSet<HabitChallengeLink> ChallengeLinks => Set<HabitChallengeLink>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Habit>(e =>
        {
            e.ToTable("habits");
            e.HasKey(h => h.Id);
            e.Ignore(h => h.Schedule);
            e.Property(h => h.Name).HasMaxLength(80).IsRequired();
            e.Property(h => h.Description).HasMaxLength(500);
            e.Property(h => h.Category).HasConversion<string>().HasMaxLength(32);
            e.Property(h => h.FrequencyType).HasConversion<string>().HasMaxLength(16);
            e.PrimitiveCollection(h => h.DaysOfWeek).ElementType(t => t.HasConversion<string>());
            e.Property(h => h.TargetValue).HasPrecision(10, 2);
            e.Property(h => h.TargetUnit).HasMaxLength(16);
            e.HasIndex(h => h.UserId);
            e.HasMany(h => h.ChallengeLinks).WithOne().HasForeignKey(l => l.HabitId);
        });

        modelBuilder.Entity<ActivityLog>(e =>
        {
            e.ToTable("activity_logs");
            e.HasKey(l => l.Id);
            e.Property(l => l.Status).HasConversion<string>().HasMaxLength(8);
            e.Property(l => l.Source).HasConversion<string>().HasMaxLength(16);
            e.Property(l => l.Value).HasPrecision(10, 2);
            e.Property(l => l.Unit).HasMaxLength(16);
            e.Property(l => l.Provider).HasMaxLength(32);
            e.Property(l => l.ExternalEventId).HasMaxLength(100);
            e.HasOne<Habit>().WithMany().HasForeignKey(l => l.HabitId);
            e.HasIndex(l => new { l.HabitId, l.LogDate }).IsUnique();
            e.HasIndex(l => new { l.UserId, l.LogDate });
            e.HasIndex(l => new { l.Provider, l.ExternalEventId }).IsUnique()
                .HasFilter("provider IS NOT NULL AND external_event_id IS NOT NULL");
        });

        modelBuilder.Entity<HabitChallengeLink>(e =>
        {
            e.ToTable("habit_challenge_links");
            e.HasKey(l => new { l.HabitId, l.ChallengeId });
        });

        modelBuilder.AddProcessedEvents();
    }
}
