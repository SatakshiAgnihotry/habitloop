using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;

namespace HabitLoop.Seed;

/// <summary>
/// Creates the demo world through the public API, exactly like real users would, so every event flows
/// (Analytics fills DynamoDB, Recommendation recalculates in the background):
/// <list type="bullet">
/// <item>4 users (Asha is the main demo account), 3 communities (one private), 3 challenges (one private, with an invite).</item>
/// <item>Habits that started 28 days ago with 4 weeks of Done/Missed history, shaped so each recommendation rule fires
///   for Asha: Timing (Morning Run planned 18:00, done ~07:00), WeakWeekday (Yoga Sundays), Frequency down (Reading),
///   Frequency up (Water), plus a Challenge ("Monsoon 10K") and a Community ("Weekend Cyclists") to join.</item>
/// </list>
/// The history is deterministic (no randomness), so the demo looks the same every time. Re-running is safe: if the
/// demo users exist it stops without changing anything.
/// </summary>
public sealed class DemoSeeder(HttpClient http, string password, TextWriter log, TimeProvider? clock = null)
{
    public const string Domain = "example.com";
    public const int HistoryDays = 28;
    private const string Timezone = "Asia/Kolkata";

    private readonly TimeZoneInfo _zone = UserTime.FindZone(Timezone);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private int _calls;

    public static string Email(string name) => $"{name.ToLowerInvariant()}.demo@{Domain}";

    public sealed record SeedResult(bool Created, IReadOnlyDictionary<string, string> Tokens, IReadOnlyDictionary<string, Guid> Ids);

    public async Task<SeedResult> RunAsync(CancellationToken ct = default)
    {
        var today = UserTime.Today(_zone, _clock);
        var start = today.AddDays(-HistoryDays);
        var ids = new Dictionary<string, Guid>();

        using (var probe = await SendAsync(HttpMethod.Post, "api/auth/login", null, new { email = Email("Asha"), password }, ct, allowFailure: true))
        {
            if (probe.IsSuccessStatusCode)
            {
                log.WriteLine($"Demo data already exists (log in as {Email("Asha")}). Nothing changed.");
                log.WriteLine("To start again: docker compose down -v, then up --build and run the seed again.");
                return new SeedResult(false, new Dictionary<string, string>(), ids);
            }
        }

        log.WriteLine($"Seeding demo data: today is {today:yyyy-MM-dd} ({Timezone}), history starts {start:yyyy-MM-dd}");
        var tokens = new Dictionary<string, string>();
        foreach (var (name, interests) in new (string, ActivityCategory[])[]
                 {
                     ("Asha", [ActivityCategory.Running, ActivityCategory.Yoga, ActivityCategory.Cycling]),
                     ("Ravi", [ActivityCategory.Running, ActivityCategory.Cycling]),
                     ("Meera", [ActivityCategory.Yoga, ActivityCategory.Meditation]),
                     ("Kiran", [ActivityCategory.Running]),
                 })
        {
            var auth = await DataAsync(HttpMethod.Post, "api/auth/register", null,
                new { email = Email(name), password, displayName = name, timezone = Timezone }, ct);
            tokens[name] = auth.GetProperty("token").GetString()!;
            ids[name] = auth.GetProperty("user").GetProperty("id").GetGuid();
            await DataAsync(HttpMethod.Put, "api/users/me", tokens[name], new { displayName = name, timezone = Timezone, interests }, ct);
        }
        log.WriteLine("  users: Asha, Ravi, Meera, Kiran");

        var runners = await CreateCommunityAsync(tokens["Ravi"], "Pune Runners", "Morning and evening runs around Pune.",
            ActivityCategory.Running, Visibility.Public, ct);
        var mindful = await CreateCommunityAsync(tokens["Meera"], "Mindful Mornings", "Yoga and meditation, invite only.",
            ActivityCategory.Yoga, Visibility.Private, ct);
        var cyclists = await CreateCommunityAsync(tokens["Ravi"], "Weekend Cyclists", "Long rides on Saturdays and Sundays.",
            ActivityCategory.Cycling, Visibility.Public, ct);
        ids["Pune Runners"] = runners.Id;
        ids["Mindful Mornings"] = mindful.Id;
        ids["Weekend Cyclists"] = cyclists.Id;
        await DataAsync(HttpMethod.Post, $"api/communities/{runners.Id}/join", tokens["Asha"], new { }, ct);
        await DataAsync(HttpMethod.Post, $"api/communities/{runners.Id}/join", tokens["Kiran"], new { }, ct);
        await DataAsync(HttpMethod.Post, "api/communities/join-by-code", tokens["Asha"], new { inviteCode = mindful.InviteCode }, ct);
        log.WriteLine($"  communities: Pune Runners (public), Mindful Mornings (private, code {mindful.InviteCode}), Weekend Cyclists (public)");

        var fiveK = await CreateChallengeAsync(tokens["Ravi"], runners.Id, "30-day 5K streak", "Run 5 km on 25 of 30 days.",
            ActivityCategory.Running, Visibility.Public, today.AddDays(-20), today.AddDays(9), 25, ct);
        await DataAsync(HttpMethod.Post, $"api/challenges/{fiveK}/join", tokens["Asha"], new { }, ct, runners.Id);
        await DataAsync(HttpMethod.Post, $"api/challenges/{fiveK}/join", tokens["Kiran"], new { }, ct, runners.Id);
        var monsoon = await CreateChallengeAsync(tokens["Kiran"], runners.Id, "Monsoon 10K", "Build up to a 10K before the rains.",
            ActivityCategory.Running, Visibility.Public, today.AddDays(3), today.AddDays(33), 20, ct);
        var yogaChallenge = await CreateChallengeAsync(tokens["Meera"], mindful.Id, "21 days of yoga", "A short session every morning.",
            ActivityCategory.Yoga, Visibility.Private, today.AddDays(-14), today.AddDays(6), 18, ct);
        var invite = await DataAsync(HttpMethod.Post, $"api/challenges/{yogaChallenge}/invites", tokens["Meera"],
            new { inviteeUserId = ids["Asha"] }, ct, mindful.Id);
        await DataAsync(HttpMethod.Post, $"api/invites/{invite.GetProperty("id").GetGuid()}/accept", tokens["Asha"], new { }, ct, mindful.Id);
        ids["30-day 5K streak"] = fiveK;
        ids["Monsoon 10K"] = monsoon;
        ids["21 days of yoga"] = yogaChallenge;
        log.WriteLine("  challenges: 30-day 5K streak, Monsoon 10K (Asha not joined), 21 days of yoga (private, Asha invited)");

        var habits = new List<(string Owner, string Name, Guid Id)>();
        async Task<Guid> Habit(string owner, string name, ActivityCategory category, HabitSchedule schedule, Guid? challenge,
            Guid? communityId, Func<int, DateOnly, (LogStatus? Status, TimeOnly? At)> pattern, decimal? target = null, string? unit = null)
        {
            var habit = await DataAsync(HttpMethod.Post, "api/habits", tokens[owner], new
            {
                name, category, schedule, startDate = start, targetValue = target, targetUnit = unit,
            }, ct);
            var habitId = habit.GetProperty("id").GetGuid();
            if (challenge is { } challengeId)
                await DataAsync(HttpMethod.Post, $"api/habits/{habitId}/challenges/{challengeId}", tokens[owner], new { }, ct);

            for (var i = 0; i < HistoryDays; i++)
            {
                var date = start.AddDays(i);
                var (status, at) = pattern(i, date);
                if (status is null)
                    continue;   // not logged: a scheduled day without a log counts as Missed in analytics
                var completedAt = status == LogStatus.Done && at is { } time ? UserTime.At(date, time, _zone) : (DateTimeOffset?)null;
                await DataAsync(HttpMethod.Post, $"api/habits/{habitId}/logs", tokens[owner], new { date, status, completedAt }, ct);
            }
            habits.Add((owner, name, habitId));
            return habitId;
        }

        static TimeOnly T(int hour, int minute) => new(hour, minute);
        var sunday = DayOfWeek.Sunday;

        await Habit("Asha", "Morning Run", ActivityCategory.Running,
            new HabitSchedule(FrequencyType.Daily, null, null, T(18, 0)), fiveK, runners.Id,
            (i, _) => i % 5 == 3 ? (i % 2 == 0 ? (null, null) : (LogStatus.Missed, null))
                : (LogStatus.Done, i % 6 == 0 ? T(6, 40 + i % 15) : i % 9 == 0 ? T(8, 5) : T(7, 5 + i % 40)),
            target: 3, unit: "km");

        await Habit("Asha", "Yoga", ActivityCategory.Yoga,
            new HabitSchedule(FrequencyType.SpecificDays, [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday, sunday], null, T(6, 30)),
            yogaChallenge, mindful.Id,
            (i, d) => d.DayOfWeek switch
            {
                DayOfWeek.Sunday => i >= HistoryDays - 7 ? (LogStatus.Done, T(9, 15)) : (LogStatus.Missed, null),
                DayOfWeek.Saturday => i % 2 == 0 ? (LogStatus.Done, T(7, 0)) : (null, null),
                DayOfWeek.Wednesday when i is >= 7 and < 14 => (null, null),
                DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday => (LogStatus.Done, T(6, 35)),
                _ => (null, null),
            });

        await Habit("Asha", "Read 20 pages", ActivityCategory.Reading,
            new HabitSchedule(FrequencyType.Daily, null, null, T(22, 0)), null, null,
            (i, _) => i % 5 is 0 or 2 ? (LogStatus.Done, T(22, 10)) : i % 5 == 4 ? (LogStatus.Missed, null) : (null, null));

        await Habit("Asha", "Drink 2L water", ActivityCategory.Hydration,
            new HabitSchedule(FrequencyType.TimesPerWeek, null, 3, null), null, null,
            (i, _) => i % 7 == 6 ? (null, null) : (LogStatus.Done, T(9 + 2 * (i % 6), 0)));

        await Habit("Ravi", "Evening Run", ActivityCategory.Running,
            new HabitSchedule(FrequencyType.Daily, null, null, T(18, 30)), fiveK, runners.Id,
            (i, _) => i % 7 == 4 ? (LogStatus.Missed, null) : (LogStatus.Done, T(18, 20 + i % 30)), target: 5, unit: "km");
        await Habit("Kiran", "Run", ActivityCategory.Running,
            new HabitSchedule(FrequencyType.TimesPerWeek, null, 4, T(6, 0)), fiveK, runners.Id,
            (_, d) => d.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Tuesday or DayOfWeek.Thursday or DayOfWeek.Saturday
                ? (LogStatus.Done, T(6, 10)) : (null, null));
        await Habit("Meera", "Sunrise Yoga", ActivityCategory.Yoga,
            new HabitSchedule(FrequencyType.Daily, null, null, T(6, 0)), yogaChallenge, mindful.Id,
            (i, _) => i % 10 == 7 ? (null, null) : (LogStatus.Done, T(6, 5)));
        await Habit("Meera", "Meditate 10 min", ActivityCategory.Meditation,
            new HabitSchedule(FrequencyType.Daily, null, null, T(21, 0)), null, null,
            (i, _) => i % 3 == 1 ? (LogStatus.Missed, null) : (LogStatus.Done, T(21, 15)));
        log.WriteLine($"  habits: {habits.Count} with {HistoryDays} days of history");

        var connection = await DataAsync(HttpMethod.Post, "api/integrations/connect", tokens["Asha"], new { provider = "mock-wearable" }, ct);
        await DataAsync(HttpMethod.Put, "api/users/me/active-community", tokens["Asha"], new { communityId = runners.Id }, ct);
        log.WriteLine($"  Asha's Mock Wearable: {connection.GetProperty("externalUserId").GetString()}");

        foreach (var (owner, name, id) in habits)
            ids[$"{owner}:{name}"] = id;
        log.WriteLine($"Done: {_calls} API calls. Log in as {Email("Asha")} (or ravi/meera/kiran) with DEMO_PASSWORD.");
        log.WriteLine("Analytics and recommendations update in the background within about 30 seconds.");
        return new SeedResult(true, tokens, ids);
    }

    private sealed record CommunityRef(Guid Id, string? InviteCode);

    private async Task<CommunityRef> CreateCommunityAsync(string token, string name, string description, ActivityCategory category,
        Visibility visibility, CancellationToken ct)
    {
        var data = await DataAsync(HttpMethod.Post, "api/communities", token, new { name, description, category, visibility }, ct);
        return new CommunityRef(data.GetProperty("id").GetGuid(),
            data.GetProperty("inviteCode").ValueKind == JsonValueKind.String ? data.GetProperty("inviteCode").GetString() : null);
    }

    private async Task<Guid> CreateChallengeAsync(string token, Guid communityId, string name, string description,
        ActivityCategory category, Visibility visibility, DateOnly startDate, DateOnly endDate, int targetDays, CancellationToken ct)
    {
        var data = await DataAsync(HttpMethod.Post, "api/challenges", token,
            new { name, description, category, visibility, startDate, endDate, targetDays }, ct, communityId);
        return data.GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> DataAsync(HttpMethod method, string path, string? token, object? body, CancellationToken ct,
        Guid? communityId = null)
    {
        using var response = await SendAsync(method, path, token, body, ct, communityId: communityId);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return json.GetProperty("data").Clone();
    }

    /// <summary>Sends one call. While services are still starting (502/503) it waits and retries for up to a minute.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token, object? body, CancellationToken ct,
        bool allowFailure = false, Guid? communityId = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
                request.Content = JsonContent.Create(body, options: HabitLoopJson.Options);
            if (token is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (communityId is { } id)
                request.Headers.Add("X-Community-Id", id.ToString());

            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, ct);
            }
            catch (HttpRequestException ex) when (attempt < 30)
            {
                log.WriteLine($"  waiting for HabitLoop ({ex.Message}) ...");
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                continue;
            }
            _calls++;

            if (response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout
                && attempt < 30)
            {
                response.Dispose();
                log.WriteLine($"  waiting for {path} (service starting) ...");
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                continue;
            }
            if (!response.IsSuccessStatusCode && !allowFailure)
            {
                var text = await response.Content.ReadAsStringAsync(ct);
                response.Dispose();
                throw new SeedFailedException($"{method} /{path} → {(int)response.StatusCode} {response.StatusCode}: {text}");
            }
            return response;
        }
    }
}

public sealed class SeedFailedException(string message) : Exception(message);
