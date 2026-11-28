using System.Text.Json;
using HabitLoop.Shared.Json;

namespace HabitLoop.Shared.Events;

/// <summary>
/// Reads our <see cref="EventEnvelope"/> out of what AWS delivers (docs/contracts/events.md §3).
/// EventBridge wraps the envelope: <c>{ "version":"0", "detail-type":"...", "source":"...", "detail": { envelope } }</c>.
/// SQS (EventBridge → SQS rule) and the Lambda both receive that wrapper.
/// A bare envelope (no wrapper) is accepted too, which makes manual testing easier.
/// </summary>
public static class EventBridgeMessage
{
    public static EventEnvelope ReadEnvelope(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ReadEnvelope(doc.RootElement);
    }

    public static EventEnvelope ReadEnvelope(JsonElement root)
    {
        var envelopeJson = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("detail", out var detail)
            ? detail
            : root;

        return envelopeJson.Deserialize<EventEnvelope>(HabitLoopJson.Options)
               ?? throw new JsonException("The message does not contain an event envelope.");
    }
}
