# Events contract (frozen)

C# source of truth: `src/Shared/HabitLoop.Contracts/Events/` (`EventEnvelope`, `EventTypes`, `EventSources`, `EventPayloads`, `IEventBus`, `IEventHandler`, `EventBridgeMessage`)
and `src/Shared/HabitLoop.Contracts/Partners/` (`PartnerWebhookBody`, `WebhookSignature`, `PartnerEventNormalizer`).
Transports: `src/Shared/HabitLoop.Shared/Messaging/`.

## 1. Envelope (every event)

```jsonc
{
  "eventId": "uuid",                 // unique per event; consumers process each ID once
  "type": "activity.logged",         // see §2
  "source": "habitloop.activity",    // see §2
  "occurredAt": "2026-11-20T01:35:00+00:00",
  "userId": "uuid | null",           // the user the event is about
  "communityId": "uuid | null",      // set only when the event belongs to a community
  "correlationId": "string | null",  // copied from X-Correlation-Id of the request that caused it
  "payload": { }                     // per type, see §4
}
```

A new event caused by another (e.g. Lambda turning `received` into `normalized`) gets a **new `eventId`** but keeps
`userId`, `communityId` and `correlationId`.

## 2. Event types, publishers and consumers

| Type | Source (publisher) | Consumers | AWS delivery |
|---|---|---|---|
| `habit.created` | `habitloop.activity` | Analytics | rule → `habitloop-analytics-queue` |
| `habit.schedule.changed` | `habitloop.activity` | Analytics, Recommendation | rule → `habitloop-analytics-queue` **and** `habitloop-recommendation-queue` |
| `habit.archived` | `habitloop.activity` | Analytics, Recommendation | rule → `habitloop-analytics-queue` **and** `habitloop-recommendation-queue` |
| `activity.logged` | `habitloop.activity` | Analytics, Recommendation | rule → `habitloop-analytics-queue` **and** `habitloop-recommendation-queue` |
| `challenge.joined` | `habitloop.challenge` | Analytics, Recommendation | rule → `habitloop-analytics-queue` **and** `habitloop-recommendation-queue` |
| `partner.event.received` | `habitloop.integration` | Partner Event Lambda | rule → Lambda `habitloop-partner-event-processor` |
| `partner.event.normalized` | `habitloop.partner-processor` | Activity, Integration | rule → `habitloop-activity-queue` **and** `habitloop-integration-queue` |
| `partner.event.rejected` | `habitloop.partner-processor` | Integration | rule → `habitloop-integration-queue` |
| `recommendation.accepted` | `habitloop.recommendation` | Analytics | rule → `habitloop-analytics-queue` |

Each queue has a DLQ (`habitloop-<name>-queue-dlq`, maxReceiveCount 5). The Lambda rule has its own SQS DLQ and retry policy.

Recommendations also update in the background after every log: Recommendation consumes the
four events above from a new queue **`habitloop-recommendation-queue`** (+ DLQ). It only marks the user for a re-run, so the
events' payloads don't matter to it. `recommendation.accepted` carries `communityId` in the envelope for
Challenge/Community suggestions.

## 3. Transport

**AWS.** The publisher calls `PutEvents` on bus `habitloop-bus` with `Source = envelope.source`,
`DetailType = envelope.type`, `Detail = <envelope JSON>`. Rules match on `detail-type`.
SQS receives EventBridge's wrapper. Consumers read the envelope from its `detail` field:
```jsonc
{ "version": "0", "id": "...", "detail-type": "activity.logged", "source": "habitloop.activity", "detail": { /* envelope */ } }
```
The Lambda receives the same wrapper directly.

**Local (Docker Compose).** `LocalEventBus` POSTs the envelope to `http://event-router:8080/events`.
The event-router applies the same table as §2. For `partner.event.received` it runs the **same normalizer class as
the Lambda** (shared library), then routes the result. Each consumer gets a POST of the bare envelope to
`http://<service>:8080/internal/events`. The router retries 3 times with backoff and logs failures. There is no DLQ locally.

Either way, the consumer calls the same `IEventHandler.HandleAsync(envelope)`.

**Publishing never fails the user's action.** If the router or EventBridge can't be reached, the
change is still saved and the request still succeeds; the service logs `EventFailed` (CloudWatch can alarm on it).
Known limitation: that one event is lost (no outbox). Written up in `docs/Scope_and_Assumptions.md`.

**Event-router details (local only).** `POST /events` answers 202 at once and delivers in the background (like
EventBridge). Targets come from config `Router__Targets__<service-name>` (e.g. `Router__Targets__activity-service`);
a target that isn't configured is skipped with an `EventSkipped` log.
`GET /routes` shows the table, the targets and how many events are in flight.

**Correlation.** While a consumer handles an event, the event's `correlationId` is the current correlation ID, so
outgoing calls and the events it publishes keep it (also on SQS, where there is no HTTP request).

**Partner Event Lambda.** Runtime `dotnet10`, handler
`HabitLoop.PartnerEventProcessor::HabitLoop.PartnerEventProcessor.Function::HandleAsync`, environment `EVENT_BUS_NAME`
(default `habitloop-bus`). Zip deployment (`dotnet publish`, see the AWS guide step 8.1). It references only `HabitLoop.Contracts` (no ASP.NET Core).

## 4. Payloads

```jsonc
// habit.created
{ "habitId": "uuid", "name": "Morning Run", "category": "Running",
  "schedule": { "frequencyType": "Daily", "daysOfWeek": null, "timesPerWeek": null, "preferredTime": "07:00" },
  "targetValue": 5, "targetUnit": "km", "startDate": "2026-11-17" }

// habit.schedule.changed
{ "habitId": "uuid", "schedule": { /* new */ }, "previousSchedule": { /* old */ },
  "reason": "Recommendation",        // User | Recommendation
  "recommendationId": "uuid | null" }

// habit.archived
{ "habitId": "uuid", "archivedOn": "2026-11-25" }

// activity.logged  (new log, or a status change on an existing one)
{ "logId": "uuid", "habitId": "uuid", "category": "Running", "date": "2026-11-20",
  "status": "Done", "previousStatus": null,    // null = new log; otherwise the old status
  "source": "Wearable", "completedAt": "2026-11-20T01:35:00+00:00", "localHour": 7,
  "value": 5.2, "unit": "km",
  "challenges": [ { "challengeId": "uuid", "communityId": "uuid" } ] }   // challenges this habit is linked to

// challenge.joined   (envelope.communityId is set)
{ "challengeId": "uuid", "challengeName": "30-day 5K streak", "category": "Running", "displayName": "Asha",
  "startDate": "2026-11-20", "endDate": "2026-12-19", "targetDays": 30 }

// partner.event.received
{ "rawEventId": "uuid", "provider": "mock-wearable", "externalEventId": "mw-evt-81c2",
  "externalUserId": "mw-3f9a1c", "connectionId": "uuid",
  "data": { /* the partner body exactly as received, §6 */ } }

// partner.event.normalized   (always km and minutes)
{ "rawEventId": "uuid", "provider": "mock-wearable", "externalEventId": "mw-evt-81c2",
  "category": "Running", "deviceCategory": "Wrist",      // Wrist | Phone | Other
  "startedAt": "...", "endedAt": "...", "distanceKm": 4.99, "durationMinutes": 31, "steps": 4200 }

// partner.event.rejected
{ "rawEventId": "uuid", "provider": "mock-wearable", "externalEventId": "mw-evt-81c2",
  "reason": "Unknown activityType 'kayak'" }

// recommendation.accepted
{ "recommendationId": "uuid", "type": "Timing", "habitId": "uuid | null", "challengeId": null, "communityId": null }
```

Known limitation: Analytics keeps the habit name from `habit.created`. A later rename is not sent as an event.

## 5. Idempotency (required for every consumer)

SQS and the router can deliver the same event more than once.
- Postgres services: table `processed_events(event_id PK, event_type, processed_at)`. Insert the row in the **same
  transaction** as the change; on a duplicate key, skip.
- Analytics (DynamoDB): conditional put of item `pk=EVENT#<eventId>, sk=EVENT` (`attribute_not_exists(pk)`), TTL 7 days.
  The marker is written **after** the changes (a crash half-way is redone on retry), and every write is itself
  conditional on the event time (`v` = `occurredAt` in UTC ticks), so a duplicate or an older event arriving late never
  overwrites newer data.
- Wearable logs are also protected by the unique (`provider`, `external_event_id`) index in `activity_logs`.

## 6. Partner webhook (Mock Wearable → Integration)

`POST /api/webhooks/mock-wearable`

Headers:
```
Content-Type: application/json
X-HL-Timestamp: 1763602500                     // Unix seconds
X-HL-Signature: sha256=<lower-case hex>        // HMAC-SHA256(secret, "<timestamp>.<raw body bytes>")
```
- Secret = `Webhooks__MockWearable__Secret` (from `WEBHOOK_SECRET`).
- Reject with **401** if the signature doesn't match (constant-time compare) or the timestamp is more than **300 s** from now.
  Log `WebhookSignatureInvalid`.
- Duplicate `eventId` from the same provider → 200 with the existing `rawEventId` (no new publish).

Body (partner format, deliberately **not** our format, so the Lambda has something to normalize):
```jsonc
{
  "eventId": "mw-evt-81c2",          // partner's unique ID → externalEventId
  "partnerUserId": "mw-3f9a1c",      // → device_connections.external_user_id
  "deviceType": "watch",             // watch | band | phone | <other>
  "activityType": "run",             // run | walk | ride | swim | workout
  "distance": 3.1,                   // optional, ≥ 0
  "distanceUnit": "mi",              // km | mi (required if distance is set)
  "durationSec": 1860,               // optional, ≥ 0, ≤ 86400
  "steps": 4200,                     // optional, ≥ 0
  "startTime": "2026-11-20T01:30:00Z",
  "endTime": "2026-11-20T02:01:00Z"
}
```

Normalizer rules (Lambda and local router share this code):

| Partner | Normalized |
|---|---|
| `activityType` run / walk / ride / swim / workout | `category` Running / Walking / Cycling / Swimming / Workout |
| `distance` + `distanceUnit` mi | `distanceKm` = distance × 1.609344, rounded to 2 decimals |
| `distanceUnit` km | `distanceKm` = distance |
| `durationSec` | `durationMinutes` = round(durationSec / 60) |
| `deviceType` watch, band / phone / other | `deviceCategory` Wrist / Phone / Other |

Rejected (→ `partner.event.rejected`) when: unknown `activityType`; `startTime` or `endTime` missing or not ISO-8601;
`endTime` < `startTime`; `startTime` more than 5 min in the future; negative numbers; `distance` without a valid unit;
`durationSec` > 86400.
