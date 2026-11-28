using System.Globalization;
using System.Text.Json;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;

namespace HabitLoop.Shared.Partners;

/// <summary>
/// Validates, enriches and normalizes a <c>partner.event.received</c> event (rules in docs/contracts/events.md §6).
/// The SAME class runs in the AWS Lambda (hl-partner-event-processor) and in the local event-router,
/// so local behaviour matches the cloud.
/// </summary>
public static class PartnerEventNormalizer
{
    public const decimal KmPerMile = 1.609344m;
    public const int MaxDurationSec = 86_400;
    public static readonly TimeSpan MaxFutureStart = TimeSpan.FromMinutes(5);

    private static readonly Dictionary<string, ActivityCategory> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["run"] = ActivityCategory.Running,
        ["walk"] = ActivityCategory.Walking,
        ["ride"] = ActivityCategory.Cycling,
        ["swim"] = ActivityCategory.Swimming,
        ["workout"] = ActivityCategory.Workout,
    };

    /// <summary>
    /// Turns a received event into a new <c>partner.event.normalized</c> or <c>partner.event.rejected</c> envelope.
    /// The new envelope gets a new eventId but keeps userId, communityId and correlationId (events.md §1).
    /// </summary>
    public static EventEnvelope Process(EventEnvelope received, DateTimeOffset now)
    {
        if (received.Type != EventTypes.PartnerEventReceived)
            throw new ArgumentException($"Expected '{EventTypes.PartnerEventReceived}', got '{received.Type}'.", nameof(received));

        var payload = received.GetPayload<PartnerEventReceivedPayload>();
        var result = Normalize(payload, now);

        return result.Normalized is { } normalized
            ? EventEnvelope.Create(EventTypes.PartnerEventNormalized, EventSources.PartnerProcessor, normalized,
                received.UserId, received.CommunityId, received.CorrelationId)
            : EventEnvelope.Create(EventTypes.PartnerEventRejected, EventSources.PartnerProcessor, result.Rejected!,
                received.UserId, received.CommunityId, received.CorrelationId);
    }

    /// <summary>Applies the rules to one payload. Exactly one of the two results is set.</summary>
    public static NormalizationResult Normalize(PartnerEventReceivedPayload received, DateTimeOffset now)
    {
        NormalizationResult Reject(string reason) => new(null,
            new PartnerEventRejectedPayload(received.RawEventId, received.Provider, received.ExternalEventId, reason));

        PartnerWebhookBody? body;
        try
        {
            body = received.Data.Deserialize<PartnerWebhookBody>(HabitLoopJson.Options);
        }
        catch (JsonException ex)
        {
            return Reject($"Body has an invalid field: {Shorten(ex.Message)}");
        }
        if (body is null)
            return Reject("Body is empty");

        if (string.IsNullOrWhiteSpace(body.ActivityType) || !Categories.TryGetValue(body.ActivityType.Trim(), out var category))
            return Reject($"Unknown activityType '{body.ActivityType}'");

        if (!TryParseTimestamp(body.StartTime, out var startedAt))
            return Reject("startTime is missing or not ISO-8601");
        if (!TryParseTimestamp(body.EndTime, out var endedAt))
            return Reject("endTime is missing or not ISO-8601");
        if (endedAt < startedAt)
            return Reject("endTime is before startTime");
        if (startedAt > now + MaxFutureStart)
            return Reject("startTime is more than 5 minutes in the future");

        if (body.Distance < 0 || body.DurationSec < 0 || body.Steps < 0)
            return Reject("Negative numbers are not allowed");
        if (body.DurationSec > MaxDurationSec)
            return Reject($"durationSec is more than {MaxDurationSec}");

        decimal? distanceKm = null;
        if (body.Distance is { } distance)
        {
            distanceKm = body.DistanceUnit?.Trim().ToLowerInvariant() switch
            {
                "km" => distance,
                "mi" => Math.Round(distance * KmPerMile, 2, MidpointRounding.AwayFromZero),
                _ => null,
            };
            if (distanceKm is null)
                return Reject($"distance needs distanceUnit 'km' or 'mi' (got '{body.DistanceUnit}')");
        }

        int? durationMinutes = body.DurationSec is { } seconds
            ? (int)Math.Round(seconds / 60m, MidpointRounding.AwayFromZero)
            : null;

        var deviceCategory = body.DeviceType?.Trim().ToLowerInvariant() switch
        {
            "watch" or "band" => "Wrist",
            "phone" => "Phone",
            _ => "Other",
        };

        return new NormalizationResult(new PartnerEventNormalizedPayload(
            received.RawEventId, received.Provider, received.ExternalEventId,
            category, deviceCategory, startedAt.ToUniversalTime(), endedAt.ToUniversalTime(),
            distanceKm, durationMinutes, body.Steps), null);
    }

    private static bool TryParseTimestamp(string? text, out DateTimeOffset value) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value)
        && text!.Contains('T');

    private static string Shorten(string message) => message.Length <= 200 ? message : message[..200];
}

/// <summary>Result of <see cref="PartnerEventNormalizer.Normalize"/>: exactly one property is non-null.</summary>
public sealed record NormalizationResult(PartnerEventNormalizedPayload? Normalized, PartnerEventRejectedPayload? Rejected);
