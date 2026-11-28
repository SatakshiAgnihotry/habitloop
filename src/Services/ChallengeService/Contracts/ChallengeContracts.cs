using System.ComponentModel.DataAnnotations;
using HabitLoop.ChallengeService.Domain;
using HabitLoop.Shared.Domain;

namespace HabitLoop.ChallengeService.Contracts;

public sealed record CreateCommunityRequest
{
    [Required, MinLength(3), MaxLength(80)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; init; }

    public ActivityCategory? Category { get; init; }

    public Visibility Visibility { get; init; } = Visibility.Public;
}

public sealed record JoinByCodeRequest
{
    [Required, MinLength(4), MaxLength(12)]
    public string InviteCode { get; init; } = string.Empty;
}

/// <param name="InviteCode">Only shown to members of a private community; otherwise null.</param>
/// <param name="MyRole">The caller's role, or null if not a member.</param>
public sealed record CommunityDto(
    Guid Id,
    string Name,
    string? Description,
    ActivityCategory? Category,
    Visibility Visibility,
    string? InviteCode,
    int MemberCount,
    CommunityRole? MyRole,
    DateTimeOffset CreatedAt);

public sealed record MemberDto(Guid UserId, string DisplayName, CommunityRole Role, DateTimeOffset JoinedAt);

public sealed record CreateChallengeRequest
{
    [Required, MinLength(3), MaxLength(80)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; init; }

    [Required]
    public ActivityCategory? Category { get; init; }

    public Visibility Visibility { get; init; } = Visibility.Public;

    [Required]
    public DateOnly? StartDate { get; init; }

    [Required]
    public DateOnly? EndDate { get; init; }

    /// <summary>1 to the number of days from startDate to endDate (inclusive).</summary>
    [Required, Range(1, int.MaxValue)]
    public int? TargetDays { get; init; }
}

/// <param name="PendingInviteId">The caller's pending invite for this challenge, if any.</param>
public sealed record ChallengeDto(
    Guid Id,
    Guid CommunityId,
    string Name,
    string? Description,
    ActivityCategory Category,
    Visibility Visibility,
    DateOnly StartDate,
    DateOnly EndDate,
    int TargetDays,
    Guid CreatedByUserId,
    int ParticipantCount,
    bool IsParticipant,
    Guid? PendingInviteId);

public sealed record CreateInviteRequest
{
    [Required]
    public Guid? InviteeUserId { get; init; }
}

public sealed record InviteDto(
    Guid Id,
    Guid ChallengeId,
    string ChallengeName,
    Guid CommunityId,
    Guid InviterUserId,
    string InviterDisplayName,
    Guid InviteeUserId,
    InviteStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt);

public sealed record ParticipationDto(Guid ChallengeId, Guid CommunityId, DateTimeOffset JoinedAt);

public sealed record UserCommunityDto(Guid CommunityId, string Name, ActivityCategory? Category, CommunityRole Role);

public sealed record InternalJoinRequest
{
    [Required]
    public Guid? UserId { get; init; }

    [Required, MinLength(1), MaxLength(80)]
    public string DisplayName { get; init; } = string.Empty;
}
