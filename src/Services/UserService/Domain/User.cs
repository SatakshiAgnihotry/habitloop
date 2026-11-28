using HabitLoop.Shared.Domain;

namespace HabitLoop.UserService.Domain;

/// <summary>A HabitLoop account and profile. Table <c>users</c> in <c>users_db</c>.</summary>
public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Always stored trimmed and lower-case; unique.</summary>
    public required string Email { get; set; }

    /// <summary>BCrypt hash. The plain password is never stored or logged.</summary>
    public required string PasswordHash { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>IANA timezone, e.g. "Asia/Kolkata". Used to work out the user's "today".</summary>
    public string Timezone { get; set; } = UserDefaults.Timezone;

    /// <summary>Activity categories the user likes (for interest-based recommendations).</summary>
    public List<ActivityCategory> Interests { get; set; } = [];

    /// <summary>The community the user last switched to (a UI hint; membership is checked by Challenge Service).</summary>
    public Guid? LastActiveCommunityId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class UserDefaults
{
    public const string Timezone = "Asia/Kolkata";
}
