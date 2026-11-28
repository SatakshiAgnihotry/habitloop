# API contract (frozen)

Every body below is the `data` part of an `ApiResponse<T>` (see conventions.md §1).
🔒 = needs `Authorization: Bearer`. 🏘 = also needs `X-Community-Id`. Internal endpoints have no auth (network-protected).
Status codes follow conventions.md §2; only special cases are listed.

Shared shapes used below:

```jsonc
// HabitSchedule (same as the event payload record)
{ "frequencyType": "SpecificDays",            // Daily | SpecificDays | TimesPerWeek
  "daysOfWeek": ["Monday","Wednesday","Friday"], // only for SpecificDays, else null
  "timesPerWeek": null,                       // 1–7, only for TimesPerWeek, else null
  "preferredTime": "07:00" }                  // optional, user's local time

// ChallengeRef
{ "challengeId": "uuid", "communityId": "uuid" }
```

---

## 1. User Service

| Method | Path | Auth | Body → Data |
|---|---|---|---|
| POST | `/api/auth/register` | – | `RegisterRequest` → **201** `AuthResponse` · 400 · 409 email taken |
| POST | `/api/auth/login` | – | `LoginRequest` → `AuthResponse` · **401** wrong email/password |
| GET | `/api/users/me` | 🔒 | → `UserProfile` |
| PUT | `/api/users/me` | 🔒 | `UpdateProfileRequest` → `UserProfile` (replaces all three fields) |
| PUT | `/api/users/me/active-community` | 🔒 | `{ "communityId": "uuid" \| null }` → `UserProfile` (UI hint only, no membership check) |
| GET | `/internal/users/{id}` | internal | → `InternalUser` · 404 |

```jsonc
// RegisterRequest
{ "email": "asha@example.com", "password": "Passw0rd!", "displayName": "Asha", "timezone": "Asia/Kolkata" }
//   email: required, valid, ≤254 (stored trimmed + lower-case)
//   password: 8–100 chars, ≥1 letter and ≥1 digit
//   displayName: 1–80
//   timezone: optional IANA ID, default "Asia/Kolkata"

// LoginRequest
{ "email": "asha@example.com", "password": "Passw0rd!" }

// AuthResponse
{ "token": "eyJ...", "expiresAt": "2026-11-18T10:00:00+00:00", "user": { /* UserProfile */ } }

// UserProfile
{ "id": "uuid", "email": "asha@example.com", "displayName": "Asha", "timezone": "Asia/Kolkata",
  "interests": ["Running","Yoga"], "lastActiveCommunityId": "uuid | null", "createdAt": "..." }

// UpdateProfileRequest
{ "displayName": "Asha", "timezone": "Asia/Kolkata", "interests": ["Running","Yoga"] }  // duplicates removed

// InternalUser (no email)
{ "id": "uuid", "displayName": "Asha", "timezone": "Asia/Kolkata", "interests": ["Running"] }
```

---

## 2. Activity Service

| Method | Path | Auth | Body → Data |
|---|---|---|---|
| GET | `/api/habits?includeArchived=false` | 🔒 | → `Habit[]` (own only) |
| POST | `/api/habits` | 🔒 | `CreateHabitRequest` → **201** `Habit` · emits `habit.created` |
| GET | `/api/habits/{id}` | 🔒 | → `Habit` · 404 if not own |
| PUT | `/api/habits/{id}` | 🔒 | `UpdateHabitRequest` → `Habit` (not the schedule) |
| DELETE | `/api/habits/{id}` | 🔒 | → `null` · soft delete (`isArchived=true`), emits `habit.archived` |
| PUT | `/api/habits/{id}/schedule` | 🔒 | `HabitSchedule` → `Habit` · emits `habit.schedule.changed` (reason `User`) |
| POST | `/api/habits/{id}/logs` | 🔒 | `LogRequest` → `ActivityLog` (**201** new, 200 changed) · emits `activity.logged` |
| GET | `/api/habits/{id}/logs?from=yyyy-MM-dd&to=yyyy-MM-dd` | 🔒 | → `ActivityLog[]` (default last 30 days) |
| GET | `/api/activity/today?date=yyyy-MM-dd` | 🔒 | → `Today` (default date = today in the user's timezone) |
| POST | `/api/habits/{id}/challenges/{challengeId}` | 🔒 | → `Habit` · 403 if the user hasn't joined that challenge · 409 already linked |
| DELETE | `/api/habits/{id}/challenges/{challengeId}` | 🔒 | → `Habit` |
| GET | `/internal/users/{userId}/habits?includeArchived=false` | internal | → `Habit[]` (Recommendation) |
| GET | `/internal/users/{userId}/logs?from=&to=` | internal | → `ActivityLog[]` across all habits (Recommendation) |
| PUT | `/internal/habits/{habitId}/schedule` | internal | `{ "userId", "schedule": HabitSchedule, "recommendationId" }` → `Habit` · 404 if habit not owned by userId · emits `habit.schedule.changed` (reason `Recommendation`) |
| POST | `/internal/events` | internal | `EventEnvelope` → `null` (local event delivery; handles `partner.event.normalized`) |

```jsonc
// CreateHabitRequest
{ "name": "Morning Run", "description": "Easy pace", "category": "Running",
  "schedule": { /* HabitSchedule */ },
  "targetValue": 5, "targetUnit": "km",      // optional pair; unit: "km" | "minutes" | "steps"
  "startDate": "2026-10-23" }                // optional (added S3): default today; ≤ 60 days back, never in the future
//   name 1–80, description ≤500. Schedule rules: SpecificDays needs ≥1 day; TimesPerWeek needs 1–7.
//   startDate lets the seed data (and a user who already started) log past days.

// UpdateHabitRequest: same as CreateHabitRequest without "schedule"

// Habit
{ "id": "uuid", "name": "Morning Run", "description": "...", "category": "Running",
  "schedule": { /* HabitSchedule */ }, "targetValue": 5, "targetUnit": "km",
  "startDate": "2026-11-17", "isArchived": false, "createdAt": "...",
  "linkedChallenges": [ /* ChallengeRef */ ] }

// LogRequest
{ "date": "2026-11-20", "status": "Done", "completedAt": "2026-11-20T01:35:00Z" }
//   date: not in the future and not before startDate (user's timezone). One log per habit per date:
//   posting again for the same date changes the status. completedAt optional. Defaults:
//     Done + today            → now; localHour = that hour
//     Done + a past date      → 12:00 local time on that date, but localHour = null (only an estimate, so timing
//                               analytics/recommendations ignore it)
//     Missed                  → completedAt and localHour null
//   Posting the SAME status again → 200, no event (only an explicit new completedAt is applied).
//   Archived habit → 400 for PUT, PUT schedule, POST logs and challenge links.

// ActivityLog
{ "id": "uuid", "habitId": "uuid", "date": "2026-11-20", "status": "Done", "source": "Manual",
  "completedAt": "...", "localHour": 7, "value": 5.2, "unit": "km", "provider": null }

// Today
{ "date": "2026-11-20",
  "items": [ { "habitId": "uuid", "name": "Morning Run", "category": "Running", "preferredTime": "07:00",
               "isScheduledToday": true,
               "status": "Done",          // Done | Missed | null (not logged yet)
               "logId": "uuid | null", "source": "Wearable | Manual | null",
               "weekProgress": { "done": 2, "target": 4 } } ] }  // weekProgress only for TimesPerWeek
//   items = all non-archived habits that have started. TimesPerWeek: isScheduledToday is false once the week's
//   target is met (unless today is already logged). Weeks run Monday–Sunday.
```

**Wearable matching rule** (handler for `partner.event.normalized`): find the user's non-archived habits with the same
`category`; prefer one scheduled on that day, then the oldest. Date = local date of `startedAt` in the user's timezone
(from `GET /internal/users/{id}`). If the habit has a target in a unit the event provides (km/minutes/steps) and the value
is below it, nothing is logged. Otherwise log `Done`, `source=Wearable`. Idempotent: unique (`provider`,`externalEventId`),
and an existing `Done` log for that date is left as is.
Details: `completedAt` = the workout's `endedAt`, `localHour` from it; an existing `Missed` log becomes `Done`
(`activity.logged` with `previousStatus: "Missed"`); `value`/`unit` = the habit's target unit if the event has it, else
km, else minutes, else steps; a workout whose local date is after the user's today is skipped.

---

## 3. Challenge Service: owns communities = tenants

| Method | Path | Auth | Body → Data |
|---|---|---|---|
| GET | `/api/communities` | 🔒 | → `Community[]` the user belongs to |
| GET | `/api/communities/discover?category=Running` | 🔒 | → `Community[]` public ones the user hasn't joined |
| POST | `/api/communities` | 🔒 | `CreateCommunityRequest` → **201** `Community` (creator = Owner; private gets an invite code) |
| GET | `/api/communities/{id}` | 🔒 | → `Community` · 404 if private and not a member |
| GET | `/api/communities/{id}/members` | 🔒 | → `Member[]` · 403 if not a member (404 if the community is private, so it isn't revealed) |
| POST | `/api/communities/{id}/join` | 🔒 | → `Community` · 403 if private · 409 already a member |
| POST | `/api/communities/join-by-code` | 🔒 | `{ "inviteCode": "K7Q2MX9A" }` → `Community` · 404 bad code · 409 |
| GET | `/api/challenges` | 🔒🏘 | → `Challenge[]` feed: public challenges + private ones I'm in or invited to |
| POST | `/api/challenges` | 🔒🏘 | `CreateChallengeRequest` → **201** `Challenge` (creator joins automatically) |
| GET | `/api/challenges/{id}` | 🔒🏘 | → `Challenge` · 404 other community, or private and not participant/invited |
| POST | `/api/challenges/{id}/join` | 🔒🏘 | → `Challenge` · 403 private (use the invite) · 409 · emits `challenge.joined` |
| POST | `/api/challenges/{id}/invites` | 🔒🏘 | `{ "inviteeUserId": "uuid" }` → **201** `Invite` · 403 inviter not a participant · 400 invitee not a member · 409 pending invite / already in |
| GET | `/api/invites` | 🔒🏘 | → `Invite[]` my **pending** invites in the active community |
| POST | `/api/invites/{id}/accept` | 🔒🏘 | → `Challenge` · emits `challenge.joined` |
| POST | `/api/invites/{id}/decline` | 🔒🏘 | → `Invite` |
| GET | `/internal/communities/{communityId}/members/{userId}` | internal | → `Member` · **404 = not a member** (used for tenant checks) |
| GET | `/internal/challenges/{challengeId}/participants/{userId}` | internal | → `{ "challengeId", "communityId", "joinedAt" }` · 404 = not joined (Activity link check) |
| GET | `/internal/users/{userId}/communities` | internal | → `[{ "communityId", "name", "category", "role" }]` |
| GET | `/internal/challenges/discover?userId=&categories=Running,Yoga` | internal | → `Challenge[]` public, active/upcoming, in the user's communities, not joined (Recommendation) |
| GET | `/internal/communities/discover?userId=&categories=` | internal | → `Community[]` public, not joined (Recommendation) |
| POST | `/internal/challenges/{challengeId}/participants` | internal | `{ "userId", "displayName" }` → `Challenge` · emits `challenge.joined` (Accept on a recommendation) |
| POST | `/internal/communities/{communityId}/members` | internal | `{ "userId", "displayName" }` → `Community` (public only) |

The member's `displayName` is copied from the JWT `name` claim when they join (Challenge has no user table).

```jsonc
// CreateCommunityRequest
{ "name": "Pune Runners", "description": "...", "category": "Running", "visibility": "Private" }  // name 3–80, category optional

// Community
{ "id": "uuid", "name": "Pune Runners", "description": "...", "category": "Running", "visibility": "Private",
  "inviteCode": "K7Q2MX9A",     // only shown to members of a private community, else null
  "memberCount": 12, "myRole": "Owner", // Owner | Member | null
  "createdAt": "..." }

// Member
{ "userId": "uuid", "displayName": "Asha", "role": "Member", "joinedAt": "..." }

// CreateChallengeRequest
{ "name": "30-day 5K streak", "description": "...", "category": "Running", "visibility": "Public",
  "startDate": "2026-11-20", "endDate": "2026-12-19", "targetDays": 30 }
//   endDate ≥ startDate; 1 ≤ targetDays ≤ days in range

// Challenge
{ "id": "uuid", "communityId": "uuid", "name": "...", "description": "...", "category": "Running",
  "visibility": "Public", "startDate": "...", "endDate": "...", "targetDays": 30,
  "createdByUserId": "uuid", "participantCount": 8, "isParticipant": true,
  "pendingInviteId": "uuid | null" }   // my pending invite for this challenge, if any

// Invite
{ "id": "uuid", "challengeId": "uuid", "challengeName": "...", "communityId": "uuid",
  "inviterUserId": "uuid", "inviterDisplayName": "Asha", "inviteeUserId": "uuid",
  "status": "Pending", "createdAt": "...", "respondedAt": null }
```

---

## 4. Integration Service

| Method | Path | Auth | Body → Data |
|---|---|---|---|
| GET | `/api/integrations/providers` | 🔒 | → `Provider[]` (just `mock-wearable`) |
| GET | `/api/integrations` | 🔒 | → `Connection[]` (own) |
| POST | `/api/integrations/connect` | 🔒 | `{ "provider": "mock-wearable" }` → **201** `Connection` · 409 already connected |
| DELETE | `/api/integrations/{id}` | 🔒 | → `Connection` (status `Disconnected`) |
| GET | `/api/integrations/events?limit=20` | 🔒 | → `RawEvent[]` newest first (own) |
| POST | `/api/integrations/{id}/simulate` | 🔒 | `SimulateRequest` → **202** `RawEvent`. Builds a partner body, signs it and POSTs it to its own webhook (same path a real partner uses). |
| POST | `/api/webhooks/{provider}` | **signature** | partner body (events.md §6) → **202** `{ "rawEventId" }` · 401 bad/old signature · 200 duplicate (same `rawEventId`) · 404 unknown provider |
| POST | `/internal/events` | internal | `EventEnvelope` → `null` (handles `partner.event.normalized`, `partner.event.rejected`) |

```jsonc
// Provider
{ "key": "mock-wearable", "name": "Mock Wearable", "description": "Simulated fitness band",
  "activityTypes": ["run","walk","ride","swim","workout"] }

// Connection
{ "id": "uuid", "provider": "mock-wearable", "externalUserId": "mw-3f9a1c", "status": "Connected",
  "connectedAt": "...", "disconnectedAt": null, "lastEventAt": "... | null" }

// SimulateRequest (all optional; defaults: run, 5 km, 30 min, startedAt = now − duration, i.e. it just ended).
//   Send {} for all defaults. Any activityType is accepted here (e.g. "kayak"), so the rejected path can be demoed.
//   400 if the connection is Disconnected.
{ "activityType": "run", "distance": 3.1, "distanceUnit": "mi", "durationMinutes": 28, "steps": 4200,
  "startedAt": "2026-11-20T01:30:00Z" }

// RawEvent
{ "id": "uuid", "provider": "mock-wearable", "externalEventId": "mw-evt-...", "activityType": "run",
  "status": "Processed",   // Received | Processed | Rejected
  "rejectionReason": null, "receivedAt": "...", "processedAt": "..." }
```

Unknown `partnerUserId` (no active connection): stored with status `Rejected`, reason `Unknown partner user`, not published, still 202.
Webhook body that isn't JSON, or lacks `eventId` / `partnerUserId` (strings, ≤ 100 chars) → 400. Everything else in the body is
checked by the normalizer (Lambda), not by the webhook. Order of checks: unknown provider 404 → signature 401 → body 400.

---

## 5. Analytics Service

| Method | Path | Auth | Data |
|---|---|---|---|
| GET | `/api/analytics/me/summary` | 🔒 | `Summary` |
| GET | `/api/analytics/habits/{id}` | 🔒 | `HabitStats` · 404 if not own |
| GET | `/api/analytics/challenges/{id}/leaderboard` | 🔒🏘 | `Leaderboard` · 403 not a member (checked via Challenge internal) |
| GET | `/api/analytics/communities/{id}/cohorts?weeks=6` | 🔒 | `Cohorts` · 403 not a member |
| POST | `/internal/events` | internal | `EventEnvelope` → `null` |

"Missed" in analytics also counts **scheduled past days with no log**. Today is not counted as missed until it's over.

```jsonc
// Summary
{ "overall": { "activeHabits": 3, "completionPct30d": 72.5, "doneLast30d": 41, "scheduledLast30d": 57, "bestCurrentStreak": 6 },
  "habits": [ { "habitId": "uuid", "name": "Morning Run", "category": "Running",
                "currentStreak": 6, "longestStreak": 11, "completionPct30d": 80.0,
                "doneLast30d": 16, "scheduledLast30d": 20, "lastDoneDate": "2026-11-19" } ],
  "last30Days": [ { "date": "2026-10-22", "done": 2, "scheduled": 3 } ] }

// HabitStats
{ "habitId": "uuid", "name": "Morning Run", "currentStreak": 6, "longestStreak": 11, "completionPct30d": 80.0,
  "trend": [ { "date": "2026-10-22", "status": "Done" } ],            // Done | Missed | NotScheduled, last 30 days
  "byHourOfDay": [ { "hour": 6, "done": 3 }, { "hour": 7, "done": 9 } ],  // 0–23, only hours with data
  "byWeekday": [ { "dayOfWeek": "Monday", "done": 3, "missed": 1, "completionPct": 75.0 } ] }

// Leaderboard
{ "challengeId": "uuid", "communityId": "uuid", "challengeName": "30-day 5K streak", "targetDays": 30,
  "entries": [ { "rank": 1, "userId": "uuid", "displayName": "Asha", "daysCompleted": 12, "progressPct": 40.0, "isMe": true } ] }

// Cohorts ("group trends")
{ "communityId": "uuid",
  "weeks": [ { "weekStart": "2026-11-16", "activeMembers": 7, "totalDone": 38, "avgDonePerActiveMember": 5.4 } ],
  "byCategory": [ { "category": "Running", "totalDone": 52 } ] }
```

Streak = consecutive **scheduled** days that are Done, counting back from today (today counts only if already Done).
For `TimesPerWeek` habits the streak counts consecutive weeks that hit the target.

Details (code: `AnalyticsService/Services/StatsCalculator.cs`):
- 30-day numbers cover the last 30 days including today, from the habit's start date. A Done on an unscheduled day shows
  in the trend but doesn't change completion. `TimesPerWeek`: each week expects `timesPerWeek` (fewer in a first,
  partial week, cut to the days inside the 30-day window); the current week never counts as behind. Per day it has no
  fixed days, so only logged days count (unlogged days are `NotScheduled`).
- `trend` leaves out today until it's logged. `byHourOfDay` uses only logs with a real time (`localHour`);
  `byWeekday` covers the whole history, Monday first, only weekdays with data.
- Archived habits leave the summary; their stats stop at the archive date. The current schedule is used for the whole
  history (known limitation).
- Leaderboard: entries come from `challenge.joined`; a day counts once (even with two linked habits) if it's inside the
  challenge's dates; ties share a rank (1, 1, 3). 404 if the challenge isn't in the `X-Community-Id` community.
- Cohorts: Done logs of habits linked to the community's challenges, per week (Monday, user's timezone);
  `weeks` 1–26, else 400.

---

## 6. Recommendation Service

| Method | Path | Auth | Body → Data |
|---|---|---|---|
| GET | `/api/recommendations?status=New` | 🔒 | → `Recommendation[]` (own; status filter optional) |
| POST | `/api/recommendations/refresh` | 🔒 | → `Recommendation[]` (runs the rules now, returns all `New`) |
| POST | `/api/recommendations/{id}/accept` | 🔒 | → `Recommendation` (`Accepted`). Timing/Frequency/WeakWeekday → `PUT /internal/habits/{id}/schedule`; Challenge → `POST /internal/challenges/{id}/participants`; Community → `POST /internal/communities/{id}/members`. Then emits `recommendation.accepted`. 409 if not `New`. |
| POST | `/api/recommendations/{id}/dismiss` | 🔒 | → `Recommendation` (`Dismissed`) |

```jsonc
// Recommendation
{ "id": "uuid", "type": "Timing",          // Timing | Frequency | WeakWeekday | Challenge | Community
  "habitId": "uuid | null", "habitName": "Morning Run | null",
  "challengeId": null, "communityId": null,
  "title": "Move Morning Run to 07:00?",
  "reason": "8 of your last 10 runs were done between 07:00 and 09:00.",
  "proposedChange": { "schedule": { /* full HabitSchedule after the change */ } },  // null for Challenge/Community
  "status": "New", "createdAt": "...", "respondedAt": null }
```

Rules: Timing (≥ 8 Done logs, a 2-hour window clearly better than the current preferred time), Frequency
(last 3 weeks < 50% → lower, > 90% → higher), WeakWeekday (one weekday mostly Missed → swap for the strongest day),
Interests (public challenges/communities matching the user's interests or habit categories, not joined).
At most one `New` recommendation per (type, habit/challenge/community); a Dismissed one is not suggested again for 7 days.

Details (code: `RecommendationService/Services/RecommendationRules.cs`, user decision: rules run on **open/Refresh
and in the background after every log**):
- **When:** `POST /refresh`; and `activity.logged`, `habit.schedule.changed`, `habit.archived`, `challenge.joined` mark
  the user, and a background worker re-runs the rules once there have been no new events for 10 s (polls every 15 s).
  A run removes `New` suggestions that no longer apply and keeps the ID of ones that still do.
- **Timing:** last ≤ 20 Done logs with a real time in 8 weeks, ≥ 8 needed; the best 2-hour window has ≥ 60% of them and
  ≥ 30 points more than the planned time's window (or no time is planned). Suggests the busiest hour, on the hour.
- **Frequency:** last 21 days before today (habit ≥ 14 days old, ≥ 6 planned). < 50% → about what the user really does
  per week (Daily → TimesPerWeek n; SpecificDays → keep the n best days). > 90% → +1 (TimesPerWeek; SpecificDays add the
  free day with most extra Done logs); never for Daily.
- **WeakWeekday:** Daily/SpecificDays, last 6 weeks. A planned weekday seen ≥ 3 times and missed ≥ 2/3, while other planned
  days are ≥ 60% done → SpecificDays: swap for the best free day; Daily: drop that day.
- **Starter tips (new habits):** a habit younger than 14 days with fewer than 8 Done logs (so Timing and Frequency
  can't fire yet) gets one Timing and one Frequency tip, both marked as starter tips:
  Timing offers the other typical time of day for its category (Running: 07:00 ↔ 18:00; no time yet → the first one);
  Frequency: Daily or 4+ a week → 3 times a week; 1–3 fixed days → the same number, any days; 1–3 times a week →
  fixed spread-out days. An accepted starter tip isn't offered again.
- **Interests:** up to 3 challenges (Challenge discover, still running) and 2 communities (most members) matching
  interests or habit categories.
- `habitName` is copied when the rule runs. Accept that the target refuses (habit gone/archived, challenge gone: 404/400/403)
  → **409**, and the suggestion is removed. Accepting a schedule change removes the other `New` schedule suggestions for
  that habit. List order: New first, newest first.
