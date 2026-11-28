# HabitLoop walkthrough: the case study's 8 steps

Works the same locally (`http://localhost:8080`, after `docker compose up` + `docker compose run --rm seed`) and on
AWS (**https://dy4b62qmjjxaz.cloudfront.net**). Each step says what to click, what you should see, and what happens
behind it. The same steps are automated in the Postman collection (folders 1–8).

Two kinds of users:
- **A brand-new user** (you, steps 1–6): shows the full flow from an empty account.
- **Asha**, the seeded demo user (`asha.demo@example.com` / `DEMO_PASSWORD`, step 7): 4 weeks of history, so the
  charts and recommendations have real data.

---

## Step 1. Register and create a habit

**Do:** open the site → **Create account** (name, email, password with a letter and a digit). Onboarding opens.
Step 1 of onboarding: **create a community**, private, for example "Pune Runners", category Running. An invite code
shows (8 characters, no look-alike letters). Step 2: **create a habit** "Morning Run", Running, daily at **07:00**,
target **3 km**.

**Behind it:**
- User Service hashes the password (BCrypt), stores the user with the browser's timezone, and returns a JWT
  (24 h). The site keeps it and sends `Authorization: Bearer …` from now on.
- Challenge Service creates the community and makes you its Owner.
- Activity Service stores the habit and its schedule → publishes **`habit.created`** → Analytics starts tracking it.

## Step 2. Join a challenge and connect the wearable

**Do:** onboarding step 3: **Connect** the Mock Wearable → Finish. Then **Challenges → + New challenge**
("30-day 5K", Running, public, 30 target days) → on the challenge page **link Morning Run**.
The header's **community switcher** shows the active community. Every challenge call carries `X-Community-Id`.

**Behind it:**
- Integration Service creates a device connection with a partner user ID (`mw-xxxxxx`).
- Challenge Service checks you're a member of the active community (middleware), saves the challenge **in that
  community only** (EF Core global filter), adds you as a participant → **`challenge.joined`** → Analytics creates
  your leaderboard entry, Recommendation marks you for a re-run.
- Linking: Activity asks Challenge (internal call, Polly) whether you're in that challenge, then stores the link.

## Step 3. The wearable sends a workout (signed webhook)

**Do:** **Wearable** page → Simulate: distance **3.1**, unit **mi**, 28 min, activity Run → **Send**.
(Or from a terminal, like an outside partner: `docker compose run --rm mock-wearable -u <your mw-id>`.)

**Behind it:** the Simulate button makes Integration act as the partner: it builds the partner's own JSON format
(`activityType: "run"`, `distance: 3.1`, `distanceUnit: "mi"`), signs it with **HMAC-SHA256** over
`"<timestamp>.<body>"` and posts it to `POST /api/webhooks/mock-wearable` with `X-HL-Signature` and `X-HL-Timestamp`.
The webhook checks the signature (constant-time) and the timestamp (±5 min), stores the **raw event** (status
**Received**), answers **202**, and publishes **`partner.event.received`**. A wrong signature gets **401** and a
`WebhookSignatureInvalid` log line; the same partner event sent twice gets **200** with the same raw event (no
second publish).

## Step 4. The Lambda validates and normalizes it

**See:** the events table on the Wearable page switches from **Received** to **Processed** within a few seconds.

**Behind it:** on AWS an EventBridge rule on `habitloop-bus` sends `partner.event.received` to the Lambda
**`habitloop-partner-event-processor`** (locally the event-router runs the same `PartnerEventNormalizer` class). It checks
the fields (known activity type, valid times, no negative numbers…), **enriches and normalizes**:
3.1 mi → **4.99 km**, 1680 s → 28 min, `run` → **Running**, `watch` → **Wrist**, and publishes
**`partner.event.normalized`**. A workout it can't use (try activity **kayak**) becomes **`partner.event.rejected`**
with a reason. CloudWatch: the Lambda's log shows `PartnerEventNormalized` with the same correlation ID.

## Step 5. The activity is logged automatically

**See:** **Dashboard** → Morning Run is **Done** with "⌚ Wearable". The habit page shows the log: 4.99 km.

**Behind it:** EventBridge → **SQS `habitloop-activity-queue`** → Activity Service (long polling). It finds your Running
habit scheduled for that day (in **your** timezone), checks the target (4.99 km ≥ 3 km), and creates the log
**Done / source Wearable / completed at the workout's end time**. Idempotent twice over: the event ID is recorded in
`processed_events` in the same transaction, and `(provider, external_event_id)` is unique. It then publishes
**`activity.logged`**. In parallel, **`habitloop-integration-queue`** → Integration marks the raw event **Processed**
(or **Rejected** + reason). Failed messages are retried by SQS and go to the DLQ after 5 tries.

The "kayak" workout: the events table says **Rejected · Unknown activityType 'kayak'**, and no log is created.

**Mark it by hand:** create a second habit (for example "Read 20 pages", Reading, daily 21:00) → on the **Dashboard**
press **✕ Missed** for it, then change your mind and press **✓ Done**: the same day's log changes status (one log
per habit and day). A past day ticked without a time counts as 12:00 local.

## Step 6. Analytics: streaks, completion, leaderboard

**See:** Dashboard tiles (current streak, completion %), the 30-day chart; the habit page (trend, completion by hour
of day and by weekday); the challenge page's **leaderboard** (you: 1 day of 30). As Asha: **Pune Runners → 30-day 5K
streak** → leaderboard **Ravi, Asha, Kiran**; **Communities → group trends** (cohorts by week).

**Behind it:** `activity.logged` → **SQS `habitloop-analytics-queue`** → Analytics Service writes to **DynamoDB**
`habitloop-analytics`: per-user day items, per-challenge progress under `COMMUNITY#<cid>#CHALLENGE#<id>`, cohort items.
Every write is conditional on the event's time, so a late or repeated event never overwrites newer data. Streaks and
percentages are worked out when you ask (unmarked past days count as Missed). The leaderboard needs
`X-Community-Id`, and Analytics checks your membership with the Challenge Service.

## Step 7. Recommendations, and Accept changes the habit

**Your own account first.** **Suggestions** → each new habit (under 14 days old, fewer than 8 Done logs) gets two
starter tips, because there is no history yet. For Morning Run (daily 07:00): "Try Morning Run in the evening
(18:00)?" and "Start Morning Run with 3 times a week?". **Accept** the timing tip → **Habits** → Morning Run now says
**at 18:00**. An accepted starter tip isn't offered again.

**With history:** log out → log in as **Asha** → **Suggestions**. Six suggestions, each with a reason from her data:
- **Timing:** "Move Morning Run to 07:00?" (planned 18:00, but most Done logs are around 07:00)
- **Weak weekday:** "Swap Sunday for Saturday for Yoga?"
- **Frequency:** "Lower Read 20 pages to 3 times a week?" and "Raise Drink 2L water to 4 times a week?"
- **Challenge** "Monsoon 10K" and **Community** "Weekend Cyclists" (they match her interests and habits)

**Accept** "Move Morning Run to 07:00?" → the habit page now says **at 07:00**. Accept "Weekend Cyclists" → it
appears in the community switcher.

**Behind it:** Recommendation Service runs rule-based checks (statistics; thresholds in `docs/contracts/api.md` §6) on
Asha's habits and logs (from Activity) and on public challenges and communities (from Challenge). It also re-runs them
in the background a few seconds after each `activity.logged` (from `habitloop-recommendation-queue`). **Accept** calls
Activity's internal schedule endpoint (or Challenge's internal join) → Activity publishes
**`habit.schedule.changed`** (reason Recommendation) → Recommendation publishes **`recommendation.accepted`** →
Analytics counts it. **Dismiss** hides a suggestion for 7 days.

## Step 8. Monitoring

**See (AWS):** CloudWatch → **`habitloop-dashboard`**: ALB requests, latency and 5xx; CPU, memory and running tasks per
service; queue and DLQ depth; Lambda invocations and errors; LoginFailed / EventFailed counters; the latest warnings
and errors. **Logs Insights**: one correlation ID across Integration → Lambda → Activity → Analytics.
**Alarms** (`habitloop-*`) send email through SNS `Habitloop-alerts`: try 8 wrong logins (Postman: the Login request with a wrong password, 8 iterations) →
`habitloop-login-failures` fires. Stop a task → the task-stopped email, and ECS starts a new one. Run the login load
(Postman performance run, 20 virtual users) → CPU above 60 % → **auto scaling** adds tasks.
**Locally:** `docker compose logs -f activity-service` shows the same JSON lines with `CorrelationId`.

---

## Tenant isolation (proof)

1. Register a second user, Meera, with her own private community.
2. Meera can't find your private community in **Communities → Discover** (only public ones are listed).
3. A crafted call with **your** community's ID, for example in Postman ("8 Tenant isolation") or:
   ```powershell
   Invoke-WebRequest "$base/api/challenges" -Headers @{ Authorization = "Bearer $meeraToken"; 'X-Community-Id' = '<your community id>' }
   ```
   → **403** `"You are not a member of this community."` (and a `TenantAccessDenied` log line). Asking for the
   leaderboard of your challenge → **403**. Without a token → **401**.
4. Meera joins with your **invite code** → now she sees the community's public challenges, but your **private**
   challenge only after you invite her and she accepts.

## Run all of it automatically

| How | Command | Covers |
|---|---|---|
| Postman / Newman | see README §3 | steps 1–7, tenant isolation, extras; 31 requests, 46 checks |
