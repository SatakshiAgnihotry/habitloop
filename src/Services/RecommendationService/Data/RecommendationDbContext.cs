using HabitLoop.RecommendationService.Domain;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.RecommendationService.Data;

/// <summary>EF Core context for <c>recommendation_db</c> (schema in docs/contracts/database.md).</summary>
public sealed class RecommendationDbContext(DbContextOptions<RecommendationDbContext> options) : DbContext(options)
{
    public DbSet<Recommendation> Recommendations => Set<Recommendation>();
    public DbSet<RecommendationRun> Runs => Set<RecommendationRun>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Recommendation>(e =>
        {
            e.ToTable("recommendations");
            e.HasKey(r => r.Id);
            e.Property(r => r.Type).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.HabitName).HasMaxLength(80);
            e.Property(r => r.Title).HasMaxLength(150).IsRequired();
            e.Property(r => r.Reason).HasMaxLength(500).IsRequired();
            e.Property(r => r.ProposedChangeJson).HasColumnName("proposed_change").HasColumnType("jsonb");
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(10);
            e.Ignore(r => r.ProposedChange);
            e.Ignore(r => r.Key);
            e.HasIndex(r => new { r.UserId, r.Status });
            e.HasIndex(r => new { r.UserId, r.Type, r.HabitId, r.ChallengeId, r.CommunityId })
                .IsUnique()
                .HasFilter("status = 'New'")
                .AreNullsDistinct(false);
        });

        modelBuilder.Entity<RecommendationRun>(e =>
        {
            e.ToTable("recommendation_runs");
            e.HasKey(r => r.UserId);
            e.Property(r => r.Version).IsConcurrencyToken();
            e.HasIndex(r => r.DirtySince);
        });

        modelBuilder.AddProcessedEvents();
    }
}
