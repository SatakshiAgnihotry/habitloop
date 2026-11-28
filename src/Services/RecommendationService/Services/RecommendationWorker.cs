using HabitLoop.RecommendationService.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HabitLoop.RecommendationService.Services;

public sealed class RecommendationWorkerOptions
{
    public const string SectionName = "Recommendations";

    /// <summary>Turn the background re-run off (then only Refresh runs the rules).</summary>
    public bool BackgroundEnabled { get; set; } = true;

    /// <summary>How often the worker looks for dirty users.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Wait until a user has had no new events for this long (a burst of logs = one run).</summary>
    public TimeSpan QuietPeriod { get; set; } = TimeSpan.FromSeconds(10);

    public int BatchSize { get; set; } = 20;
}

/// <summary>
/// Re-runs the rules for users whose data changed (see <c>RecommendationEventHandler</c>). Each user is claimed with
/// an optimistic-concurrency update first, so with several ECS tasks only one runs a given user.
/// </summary>
public sealed class RecommendationWorker(
    IServiceScopeFactory scopes,
    IOptions<RecommendationWorkerOptions> options,
    TimeProvider clock,
    ILogger<RecommendationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.BackgroundEnabled)
            return;

        using var timer = new PeriodicTimer(settings.PollInterval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunDueAsync(settings, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "RecommendationWorkerFailed");
            }
        }
    }

    /// <summary>One pass: every user that's dirty and quiet. Public so tests can run a pass directly.</summary>
    public async Task<int> RunDueAsync(RecommendationWorkerOptions settings, CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow() - settings.QuietPeriod;
        List<Guid> due;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RecommendationDbContext>();
            due = await db.Runs.AsNoTracking()
                .Where(r => r.DirtySince != null && r.DirtySince <= cutoff)
                .OrderBy(r => r.DirtySince)
                .Take(settings.BatchSize)
                .Select(r => r.UserId)
                .ToListAsync(ct);
        }

        var ran = 0;
        foreach (var userId in due)
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RecommendationDbContext>();
            var run = await db.Runs.FindAsync([userId], ct);
            if (run?.DirtySince is null || run.DirtySince > cutoff)
                continue;

            var claimedAt = run.DirtySince;
            run.DirtySince = null;
            run.LastRunAt = clock.GetUtcNow();
            run.Version++;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                continue;
            }

            try
            {
                await scope.ServiceProvider.GetRequiredService<RecommendationsService>().RunRulesAsync(userId, ct);
                ran++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "RecommendationsFailed {UserId}; will retry on the next pass", userId);
                db.ChangeTracker.Clear();
                await RecommendationsService.MarkDirtyAsync(db, userId, claimedAt!.Value, ct);
            }
        }
        return ran;
    }
}
