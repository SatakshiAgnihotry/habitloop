using System.ComponentModel.DataAnnotations;
using HabitLoop.Shared.Domain;

namespace HabitLoop.UserService.Contracts;

public sealed record RegisterRequest
{
    [Required, EmailAddress, MaxLength(254)]
    public string Email { get; init; } = string.Empty;

    /// <summary>8–100 characters, at least one letter and one digit.</summary>
    [Required, MinLength(8), MaxLength(100)]
    public string Password { get; init; } = string.Empty;

    [Required, MinLength(1), MaxLength(80)]
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>IANA timezone. Defaults to "Asia/Kolkata".</summary>
    [MaxLength(64)]
    public string? Timezone { get; init; }
}

public sealed record LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;
}

public sealed record AuthResponse(string Token, DateTimeOffset ExpiresAt, UserProfileDto User);

public sealed record UserProfileDto(
    Guid Id,
    string Email,
    string DisplayName,
    string Timezone,
    IReadOnlyList<ActivityCategory> Interests,
    Guid? LastActiveCommunityId,
    DateTimeOffset CreatedAt);

public sealed record UpdateProfileRequest
{
    [Required, MinLength(1), MaxLength(80)]
    public string DisplayName { get; init; } = string.Empty;

    [Required, MaxLength(64)]
    public string Timezone { get; init; } = string.Empty;

    public IReadOnlyList<ActivityCategory> Interests { get; init; } = [];
}

public sealed record SetActiveCommunityRequest
{
    /// <summary>The community to remember as active, or null to clear it.</summary>
    public Guid? CommunityId { get; init; }
}

/// <summary>Returned by <c>GET /internal/users/{id}</c> for other services (no email).</summary>
public sealed record InternalUserDto(
    Guid Id,
    string DisplayName,
    string Timezone,
    IReadOnlyList<ActivityCategory> Interests);
