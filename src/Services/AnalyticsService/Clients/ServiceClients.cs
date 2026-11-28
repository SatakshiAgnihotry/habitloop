using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Http;
using Microsoft.Extensions.Caching.Memory;

namespace HabitLoop.AnalyticsService.Clients;

/// <summary>User Service: the user's timezone decides what "today" and "this week" are.</summary>
public interface IUserDirectory
{
    Task<TimeZoneInfo> GetTimeZoneAsync(Guid userId, CancellationToken ct);
}

public sealed class UserServiceClient(HttpClient http, IMemoryCache cache, ILogger<UserServiceClient> logger) : IUserDirectory
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    public async Task<TimeZoneInfo> GetTimeZoneAsync(Guid userId, CancellationToken ct)
    {
        if (cache.TryGetValue(("tz", userId), out TimeZoneInfo? cached) && cached is not null)
            return cached;

        using var response = await http.GetAsync($"internal/users/{userId}", ct);
        var user = await response.ReadDataOrDefaultAsync<InternalUser>(ct);
        if (user is null)
            logger.LogWarning("User {UserId} not found in User Service, using {Timezone}", userId, UserTime.DefaultTimezone);

        var zone = UserTime.FindZone(user?.Timezone);
        cache.Set(("tz", userId), zone, CacheFor);
        return zone;
    }

    private sealed record InternalUser(Guid Id, string DisplayName, string Timezone);
}

/// <summary>Challenge Service: tenant check for the leaderboard and cohort endpoints.</summary>
public interface ICommunityDirectory
{
    Task<bool> IsMemberAsync(Guid communityId, Guid userId, CancellationToken ct);
}

public sealed class ChallengeServiceClient(HttpClient http, IMemoryCache cache) : ICommunityDirectory
{
    /// <summary>Only "is a member" is cached (≤ 60 s, conventions §7), so someone who just joined isn't blocked.</summary>
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    public async Task<bool> IsMemberAsync(Guid communityId, Guid userId, CancellationToken ct)
    {
        if (cache.TryGetValue(("member", communityId, userId), out bool _))
            return true;

        using var response = await http.GetAsync($"internal/communities/{communityId}/members/{userId}", ct);
        var member = await response.ReadDataOrDefaultAsync<Member>(ct);
        if (member is null)
            return false;
        cache.Set(("member", communityId, userId), true, CacheFor);
        return true;
    }

    private sealed record Member(Guid UserId, string DisplayName);
}
