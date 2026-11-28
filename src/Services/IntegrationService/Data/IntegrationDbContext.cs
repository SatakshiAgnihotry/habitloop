using HabitLoop.IntegrationService.Domain;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.IntegrationService.Data;

/// <summary>EF Core context for <c>integration_db</c> (schema frozen in docs/contracts/database.md).</summary>
public sealed class IntegrationDbContext(DbContextOptions<IntegrationDbContext> options) : DbContext(options)
{
    public DbSet<DeviceConnection> Connections => Set<DeviceConnection>();
    public DbSet<RawPartnerEvent> RawEvents => Set<RawPartnerEvent>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DeviceConnection>(e =>
        {
            e.ToTable("device_connections");
            e.HasKey(c => c.Id);
            e.Property(c => c.Provider).HasMaxLength(32).IsRequired();
            e.Property(c => c.ExternalUserId).HasMaxLength(100).IsRequired();
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(c => c.UserId);
            e.HasIndex(c => new { c.Provider, c.ExternalUserId }).IsUnique();
            e.HasIndex(c => new { c.UserId, c.Provider }).IsUnique().HasFilter("status = 'Connected'");
        });

        modelBuilder.Entity<RawPartnerEvent>(e =>
        {
            e.ToTable("raw_partner_events");
            e.HasKey(r => r.Id);
            e.Property(r => r.Provider).HasMaxLength(32).IsRequired();
            e.Property(r => r.ExternalEventId).HasMaxLength(100).IsRequired();
            e.Property(r => r.ActivityType).HasMaxLength(32);
            e.Property(r => r.Payload).HasColumnType("jsonb").IsRequired();
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.RejectionReason).HasMaxLength(300);
            e.Property(r => r.CorrelationId).HasMaxLength(64);
            e.HasIndex(r => new { r.Provider, r.ExternalEventId }).IsUnique();
            e.HasIndex(r => new { r.UserId, r.ReceivedAt }).IsDescending(false, true);
        });

        modelBuilder.AddProcessedEvents();
    }
}
