using System.Net;
using System.Net.Http.Json;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Http;
using HabitLoop.Shared.Json;

namespace HabitLoop.RecommendationService.Clients;

public sealed record ActivityHabit(Guid Id, string Name, ActivityCategory Category, HabitSchedule Schedule, DateOnly StartDate, bool IsArchived);

public sealed record ActivityLog(Guid HabitId, DateOnly Date, LogStatus Status, int? LocalHour);

public sealed record UserInfo(Guid Id, string DisplayName, string Timezone, IReadOnlyList<ActivityCategory> Interests);

public sealed record DiscoveredChallenge(Guid Id, Guid CommunityId, string Name, ActivityCategory Category, DateOnly StartDate,
    DateOnly EndDate, int ParticipantCount);

public sealed record DiscoveredCommunity(Guid Id, string Name, ActivityCategory? Category, int MemberCount);

/// <summary>Outcome of a change another service was asked to make on Accept.</summary>
public enum ApplyResult
{
    Applied,

    /// <summary>The habit/challenge/community is gone or not the user's (404), or no longer accepts it (400/403).</summary>
    NoLongerPossible,
}

public interface IActivityDirectory
{
    Task<IReadOnlyList<ActivityHabit>> GetHabitsAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<ActivityLog>> GetLogsAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken ct);
    Task<ApplyResult> UpdateScheduleAsync(Guid habitId, Guid userId, HabitSchedule schedule, Guid recommendationId, CancellationToken ct);
}

public sealed class ActivityServiceClient(HttpClient http) : IActivityDirectory
{
    public async Task<IReadOnlyList<ActivityHabit>> GetHabitsAsync(Guid userId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"internal/users/{userId}/habits?includeArchived=false", ct);
        return await response.ReadDataAsync<List<ActivityHabit>>(ct);
    }

    public async Task<IReadOnlyList<ActivityLog>> GetLogsAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        using var response = await http.GetAsync($"internal/users/{userId}/logs?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", ct);
        return await response.ReadDataAsync<List<ActivityLog>>(ct);
    }

    public async Task<ApplyResult> UpdateScheduleAsync(Guid habitId, Guid userId, HabitSchedule schedule, Guid recommendationId, CancellationToken ct)
    {
        using var response = await http.PutAsJsonAsync($"internal/habits/{habitId}/schedule",
            new { userId, schedule, recommendationId }, HabitLoopJson.Options, ct);
        return ToResult(response);
    }

    internal static ApplyResult ToResult(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest or HttpStatusCode.Forbidden)
            return ApplyResult.NoLongerPossible;
        response.EnsureSuccessStatusCode();
        return ApplyResult.Applied;
    }
}

public interface IUserDirectory
{
    Task<UserInfo?> GetUserAsync(Guid userId, CancellationToken ct);
}

public sealed class UserServiceClient(HttpClient http) : IUserDirectory
{
    public async Task<UserInfo?> GetUserAsync(Guid userId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"internal/users/{userId}", ct);
        return await response.ReadDataOrDefaultAsync<UserInfo>(ct);
    }
}

public interface IChallengeDirectory
{
    Task<IReadOnlyList<DiscoveredChallenge>> DiscoverChallengesAsync(Guid userId, IReadOnlyCollection<ActivityCategory> categories, CancellationToken ct);
    Task<IReadOnlyList<DiscoveredCommunity>> DiscoverCommunitiesAsync(Guid userId, IReadOnlyCollection<ActivityCategory> categories, CancellationToken ct);
    Task<ApplyResult> JoinChallengeAsync(Guid challengeId, Guid userId, string displayName, CancellationToken ct);
    Task<ApplyResult> JoinCommunityAsync(Guid communityId, Guid userId, string displayName, CancellationToken ct);
}

public sealed class ChallengeServiceClient(HttpClient http) : IChallengeDirectory
{
    public async Task<IReadOnlyList<DiscoveredChallenge>> DiscoverChallengesAsync(
        Guid userId, IReadOnlyCollection<ActivityCategory> categories, CancellationToken ct)
    {
        if (categories.Count == 0)
            return [];
        using var response = await http.GetAsync($"internal/challenges/discover?userId={userId}&categories={string.Join(',', categories)}", ct);
        return await response.ReadDataAsync<List<DiscoveredChallenge>>(ct);
    }

    public async Task<IReadOnlyList<DiscoveredCommunity>> DiscoverCommunitiesAsync(
        Guid userId, IReadOnlyCollection<ActivityCategory> categories, CancellationToken ct)
    {
        if (categories.Count == 0)
            return [];
        using var response = await http.GetAsync($"internal/communities/discover?userId={userId}&categories={string.Join(',', categories)}", ct);
        return await response.ReadDataAsync<List<DiscoveredCommunity>>(ct);
    }

    public Task<ApplyResult> JoinChallengeAsync(Guid challengeId, Guid userId, string displayName, CancellationToken ct) =>
        JoinAsync($"internal/challenges/{challengeId}/participants", userId, displayName, ct);

    public Task<ApplyResult> JoinCommunityAsync(Guid communityId, Guid userId, string displayName, CancellationToken ct) =>
        JoinAsync($"internal/communities/{communityId}/members", userId, displayName, ct);

    /// <summary>409 "already joined" counts as success (PROGRESS notes for S3).</summary>
    private async Task<ApplyResult> JoinAsync(string path, Guid userId, string displayName, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(path, new { userId, displayName }, HabitLoopJson.Options, ct);
        return response.StatusCode == HttpStatusCode.Conflict ? ApplyResult.Applied : ActivityServiceClient.ToResult(response);
    }
}
