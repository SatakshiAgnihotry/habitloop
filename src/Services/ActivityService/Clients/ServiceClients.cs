using HabitLoop.ActivityService.Services;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Http;
using Microsoft.Extensions.Caching.Memory;

namespace HabitLoop.ActivityService.Clients;

/// <summary>User Service: the user's timezone decides what "today" is.</summary>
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

    private sealed record InternalUser(Guid Id, string DisplayName, string Timezone, IReadOnlyList<ActivityCategory> Interests);
}

/// <summary>Challenge Service: has the user joined this challenge? (needed to link a habit to it)</summary>
public interface IChallengeDirectory
{
    /// <summary>The challenge's community if the user is a participant, otherwise null.</summary>
    Task<Participation?> GetParticipationAsync(Guid challengeId, Guid userId, CancellationToken ct);
}

public sealed record Participation(Guid ChallengeId, Guid CommunityId, DateTimeOffset JoinedAt);

public sealed class ChallengeServiceClient(HttpClient http) : IChallengeDirectory
{
    public async Task<Participation?> GetParticipationAsync(Guid challengeId, Guid userId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"internal/challenges/{challengeId}/participants/{userId}", ct);
        return await response.ReadDataOrDefaultAsync<Participation>(ct);
    }
}
