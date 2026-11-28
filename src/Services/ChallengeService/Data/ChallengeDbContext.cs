using HabitLoop.ChallengeService.Domain;
using HabitLoop.ChallengeService.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.ChallengeService.Data;

/// <summary>
/// EF Core context for <c>challenge_db</c> (schema frozen in docs/contracts/database.md).
/// Tenant isolation, step 2 of 2: challenges, participants and invites have a global query filter
/// <c>CommunityId == ActiveCommunityId</c>. If no community is active, they return nothing, so forgetting
/// the tenant can never leak data. Internal endpoints that must look across communities call
/// <c>IgnoreQueryFilters()</c> explicitly.
/// </summary>
public sealed class ChallengeDbContext(DbContextOptions<ChallengeDbContext> options, ITenantContext tenant)
    : DbContext(options)
{
    public DbSet<Community> Communities => Set<Community>();
    public DbSet<CommunityMembership> Memberships => Set<CommunityMembership>();
    public DbSet<Challenge> Challenges => Set<Challenge>();
    public DbSet<ChallengeParticipant> Participants => Set<ChallengeParticipant>();
    public DbSet<ChallengeInvite> Invites => Set<ChallengeInvite>();

    /// <summary>Read by the query filters on every query (EF turns it into a SQL parameter).</summary>
    public Guid? ActiveCommunityId => tenant.CommunityId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Community>(e =>
        {
            e.ToTable("communities");
            e.HasKey(c => c.Id);
            e.Property(c => c.Name).HasMaxLength(80).IsRequired();
            e.Property(c => c.Description).HasMaxLength(500);
            e.Property(c => c.Category).HasConversion<string>().HasMaxLength(32);
            e.Property(c => c.Visibility).HasConversion<string>().HasMaxLength(8);
            e.Property(c => c.InviteCode).HasMaxLength(12);
            e.HasIndex(c => c.InviteCode).IsUnique();
        });

        modelBuilder.Entity<CommunityMembership>(e =>
        {
            e.ToTable("community_memberships");
            e.HasKey(m => new { m.CommunityId, m.UserId });
            e.Property(m => m.DisplayName).HasMaxLength(80).IsRequired();
            e.Property(m => m.Role).HasConversion<string>().HasMaxLength(8);
            e.HasIndex(m => m.UserId);
            e.HasOne<Community>().WithMany().HasForeignKey(m => m.CommunityId);
        });

        modelBuilder.Entity<Challenge>(e =>
        {
            e.ToTable("challenges");
            e.HasKey(c => c.Id);
            e.Property(c => c.Name).HasMaxLength(80).IsRequired();
            e.Property(c => c.Description).HasMaxLength(500);
            e.Property(c => c.Category).HasConversion<string>().HasMaxLength(32);
            e.Property(c => c.Visibility).HasConversion<string>().HasMaxLength(8);
            e.HasIndex(c => c.CommunityId);
            e.HasOne<Community>().WithMany().HasForeignKey(c => c.CommunityId);
            e.HasQueryFilter(c => c.CommunityId == ActiveCommunityId);
        });

        modelBuilder.Entity<ChallengeParticipant>(e =>
        {
            e.ToTable("challenge_participants");
            e.HasKey(p => new { p.ChallengeId, p.UserId });
            e.Property(p => p.DisplayName).HasMaxLength(80).IsRequired();
            e.HasIndex(p => p.UserId);
            e.HasOne<Challenge>().WithMany().HasForeignKey(p => p.ChallengeId);
            e.HasQueryFilter(p => p.CommunityId == ActiveCommunityId);
        });

        modelBuilder.Entity<ChallengeInvite>(e =>
        {
            e.ToTable("challenge_invites");
            e.HasKey(i => i.Id);
            e.Property(i => i.InviterDisplayName).HasMaxLength(80).IsRequired();
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(i => i.InviteeUserId);
            e.HasIndex(i => new { i.ChallengeId, i.InviteeUserId }).IsUnique().HasFilter("status = 'Pending'");
            e.HasOne<Challenge>().WithMany().HasForeignKey(i => i.ChallengeId);
            e.HasQueryFilter(i => i.CommunityId == ActiveCommunityId);
        });
    }
}
