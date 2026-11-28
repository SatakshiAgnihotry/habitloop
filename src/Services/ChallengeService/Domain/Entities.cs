using HabitLoop.Shared.Domain;

namespace HabitLoop.ChallengeService.Domain;

/// <summary>Marks rows that belong to one community (tenant) and are filtered by it automatically.</summary>
public interface ITenantOwned
{
    Guid CommunityId { get; }
}

/// <summary>A group of users (the tenant). Public: anyone can join. Private: join with the invite code.</summary>
public sealed class Community
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public string? Description { get; set; }
    public ActivityCategory? Category { get; set; }
    public Visibility Visibility { get; set; }

    /// <summary>Private communities only: 8 characters, no look-alike characters (0/O, 1/I/L).</summary>
    public string? InviteCode { get; set; }

    public Guid OwnerUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public enum CommunityRole
{
    Owner,
    Member,
}

/// <summary>Who belongs to which community. This table IS the tenant check, so it has no global filter.</summary>
public sealed class CommunityMembership
{
    public Guid CommunityId { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Copied from the JWT "name" claim when joining (this service has no user table).</summary>
    public required string DisplayName { get; set; }

    public CommunityRole Role { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
}

public sealed class Challenge : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CommunityId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public ActivityCategory Category { get; set; }
    public Visibility Visibility { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public int TargetDays { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ChallengeParticipant : ITenantOwned
{
    public Guid ChallengeId { get; set; }
    public Guid UserId { get; set; }
    public Guid CommunityId { get; set; }
    public required string DisplayName { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
}

public enum InviteStatus
{
    Pending,
    Accepted,
    Declined,
}

public sealed class ChallengeInvite : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public Guid CommunityId { get; set; }
    public Guid InviterUserId { get; set; }
    public required string InviterDisplayName { get; set; }
    public Guid InviteeUserId { get; set; }
    public InviteStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
}
