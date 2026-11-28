# Mock Wearable (command-line partner)

A pretend fitness-band company. It sends HabitLoop a **signed webhook** (`POST /api/webhooks/mock-wearable`), the way a
real partner would. The format and signature are in [docs/contracts/events.md §6](../../docs/contracts/events.md).
The in-app **Simulate workout** button (`POST /api/integrations/{id}/simulate`) does the same thing from inside the app.

## 1. Find your partner user ID

Connect the Mock Wearable first (`POST /api/integrations/connect` with `{ "provider": "mock-wearable" }`),
then read `externalUserId` (for example `mw-3f9a1c`) from the response or from `GET /api/integrations`.

## 2. Send a workout

**With Docker (laptop, no .NET SDK needed).** Compose passes `WEBHOOK_SECRET` from `.env` and points the tool at nginx:

```powershell
docker compose run --rm mock-wearable --partner-user mw-3f9a1c
docker compose run --rm mock-wearable -u mw-3f9a1c -a run -d 3.1 --unit mi -m 28     # 3.1 miles → 4.99 km
docker compose run --rm mock-wearable -u mw-3f9a1c -a kayak                           # rejected by the normalizer
docker compose run --rm mock-wearable -u mw-3f9a1c --times 2                          # 2nd answer: 200 "Duplicate event."
docker compose run --rm mock-wearable -u mw-3f9a1c --bad-signature                    # 401
```

**With the .NET SDK** (Cloud PC):

```powershell
$env:WEBHOOK_SECRET = "<same value as in .env>"
dotnet run --project tools/mock-wearable -- --url http://localhost:8080 -u mw-3f9a1c
```

Run with `--help` for all options.

## What to expect

| Answer | Meaning |
|---|---|
| **202** `{ rawEventId }` | Accepted. A few seconds later `GET /api/integrations/events` shows it `Processed` (or `Rejected` with a reason) and, if you have a habit with the same category, `GET /api/activity/today` shows it `Done` (source `Wearable`). |
| **200** "Duplicate event." | Same `eventId` was sent before. Nothing new happens. |
| **401** | Wrong secret, or the timestamp is more than 5 minutes off. The service logs `WebhookSignatureInvalid`. |
