using System.Net.Http.Json;
using System.Threading.Channels;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;
using HabitLoop.Shared.Partners;
using HabitLoop.Shared.Tenancy;
using Microsoft.Extensions.Options;
using Serilog.Context;

namespace HabitLoop.EventRouter.Routing;

/// <summary>
/// Who gets which event: the same table as the EventBridge rules on AWS (docs/contracts/events.md §2).
/// "partner-processor" is not a service: it means "run the normalizer here", like the Lambda does on AWS.
/// </summary>
public static class EventRoutes
{
    public const string PartnerProcessor = "partner-processor";

    public static IReadOnlyDictionary<string, string[]> Table { get; } = new Dictionary<string, string[]>
    {
        [EventTypes.HabitCreated] = ["analytics-service"],
        [EventTypes.HabitScheduleChanged] = ["analytics-service", "recommendation-service"],
        [EventTypes.HabitArchived] = ["analytics-service", "recommendation-service"],
        [EventTypes.ActivityLogged] = ["analytics-service", "recommendation-service"],
        [EventTypes.ChallengeJoined] = ["analytics-service", "recommendation-service"],
        [EventTypes.PartnerEventReceived] = [PartnerProcessor],
        [EventTypes.PartnerEventNormalized] = ["activity-service", "integration-service"],
        [EventTypes.PartnerEventRejected] = ["integration-service"],
        [EventTypes.RecommendationAccepted] = ["analytics-service"],
    };
}

public sealed class RouterOptions
{
    public const string SectionName = "Router";

    /// <summary>Service name → base URL, e.g. <c>activity-service = http://activity-service:8080</c>. Empty = not running yet (skipped).</summary>
    public Dictionary<string, string> Targets { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Retries after the first attempt (backoff 1 s, 2 s, 4 s). There is no DLQ locally.</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>First retry delay; doubles each time. Tests set it to almost zero.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);
}

/// <summary>In-memory queue between <c>POST /events</c> and the worker (the local stand-in for EventBridge's async delivery).</summary>
public sealed class RouterQueue
{
    private readonly Channel<EventEnvelope> _channel = Channel.CreateUnbounded<EventEnvelope>();
    private int _pending;

    public ChannelReader<EventEnvelope> Reader => _channel.Reader;

    /// <summary>Events accepted but not fully delivered yet (handy in tests and for /routes).</summary>
    public int Pending => Volatile.Read(ref _pending);

    public void Enqueue(EventEnvelope envelope)
    {
        Interlocked.Increment(ref _pending);
        _channel.Writer.TryWrite(envelope);
    }

    public void MarkDone() => Interlocked.Decrement(ref _pending);
}

/// <summary>
/// Takes events from the queue and delivers each one to <c>POST {target}/internal/events</c> of every consumer.
/// <c>partner.event.received</c> goes through the SAME <see cref="PartnerEventNormalizer"/> as the AWS Lambda,
/// and the resulting normalized/rejected event is routed like any other.
/// </summary>
public sealed class RouterWorker(
    RouterQueue queue,
    IHttpClientFactory httpClients,
    IOptions<RouterOptions> options,
    TimeProvider clock,
    ILogger<RouterWorker> logger) : BackgroundService
{
    public const string DeliveryClientName = "router-delivery";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var envelope in queue.Reader.ReadAllAsync(stoppingToken))
        {
            using var _ = LogContext.PushProperty("CorrelationId", envelope.CorrelationId);
            try
            {
                await RouteAsync(envelope, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "EventFailed {EventType} {EventId} could not be routed", envelope.Type, envelope.EventId);
            }
            finally
            {
                queue.MarkDone();
            }
        }
    }

    private async Task RouteAsync(EventEnvelope envelope, CancellationToken ct)
    {
        if (!EventRoutes.Table.TryGetValue(envelope.Type, out var targets))
        {
            logger.LogWarning("EventUnroutable {EventType} {EventId}: no rule for this type", envelope.Type, envelope.EventId);
            return;
        }

        var deliveries = new List<Task>();
        foreach (var target in targets)
        {
            if (target == EventRoutes.PartnerProcessor)
            {
                RunPartnerProcessor(envelope);
                continue;
            }

            if (!options.Value.Targets.TryGetValue(target, out var baseUrl) || string.IsNullOrWhiteSpace(baseUrl))
            {
                logger.LogInformation("EventSkipped {EventType} {EventId} for {Target}: target not configured (not running yet)",
                    envelope.Type, envelope.EventId, target);
                continue;
            }
            deliveries.Add(DeliverAsync(envelope, target, baseUrl, ct));
        }
        await Task.WhenAll(deliveries);
    }

    /// <summary>Local stand-in for the Lambda: normalize (or reject), then route the new event.</summary>
    private void RunPartnerProcessor(EventEnvelope received)
    {
        var result = PartnerEventNormalizer.Process(received, clock.GetUtcNow());
        if (result.Type == EventTypes.PartnerEventNormalized)
            logger.LogInformation("PartnerEventNormalized {EventId} from {SourceEventId}", result.EventId, received.EventId);
        else
            logger.LogInformation("PartnerEventRejected {EventId} from {SourceEventId}: {Reason}", result.EventId, received.EventId,
                result.GetPayload<PartnerEventRejectedPayload>().Reason);
        queue.Enqueue(result);
    }

    private async Task DeliverAsync(EventEnvelope envelope, string target, string baseUrl, CancellationToken ct)
    {
        var settings = options.Value;
        var url = new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), "internal/events");
        var http = httpClients.CreateClient(DeliveryClientName);

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = JsonContent.Create(envelope, options: HabitLoopJson.Options),
                };
                if (envelope.CorrelationId is { } correlationId)
                    request.Headers.TryAddWithoutValidation(HabitLoopHeaders.CorrelationId, correlationId);

                using var response = await http.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                logger.LogInformation("EventDelivered {EventType} {EventId} to {Target}", envelope.Type, envelope.EventId, target);
                return;
            }
            catch (Exception ex) when (attempt < settings.MaxRetries && !ct.IsCancellationRequested)
            {
                var delay = settings.RetryDelay * Math.Pow(2, attempt);
                logger.LogWarning("EventRetry {EventType} {EventId} to {Target} (attempt {Attempt}) in {Delay}: {Error}",
                    envelope.Type, envelope.EventId, target, attempt + 1, delay, ex.Message);
                await Task.Delay(delay, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "EventFailed {EventType} {EventId} to {Target} after {Attempts} attempts (no DLQ locally)",
                    envelope.Type, envelope.EventId, target, attempt + 1);
                return;
            }
        }
    }
}
