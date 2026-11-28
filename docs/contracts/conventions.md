# Conventions (frozen)

## 1. Response shape

Every `/api/*` and `/internal/*` response body (success **and** error) is an `ApiResponse<T>`:

```json
{ "success": true, "message": "OK", "data": { }, "errors": null }
```

```json
{ "success": false, "message": "Validation failed.", "data": null, "errors": ["password: must contain at least one letter and one digit."] }
```

- `errors` is a list of strings, `"<field>: <problem>"` for field problems, or `null`.
- Code: `HabitLoop.Shared.Api.ApiResponse<T>`. Throw the exceptions in `HabitLoop.Shared.Errors` and the middleware builds the error response.
- Exceptions: `/health` returns plain text `Healthy`, and the webhook endpoint answers the partner with an `ApiResponse` too.

## 2. Status codes

| Code | When | Exception |
|---|---|---|
| 200 | OK (also for actions like accept/dismiss/delete; the body still has `ApiResponse`) | – |
| 201 | Something was created (`POST` that creates) | – |
| 202 | Accepted for async processing (webhook, simulate) | – |
| 400 | Invalid input, missing/invalid `X-Community-Id` header | `ValidationException` |
| 401 | Not logged in, bad/expired token, wrong email/password, bad webhook signature | `UnauthorizedException` |
| 403 | Logged in but not allowed (not a member of the community, private challenge without invite) | `ForbiddenException` |
| 404 | Doesn't exist, **or** belongs to another user/community (we don't reveal it exists) | `NotFoundException` |
| 409 | Duplicate (email taken, already joined, already connected) | `ConflictException` |
| 500 | Unexpected; details only in logs | any other exception |
| 503 | (nginx/ALB) the target service is not running | – |

**Never** return 404 for an auth problem (lesson from the LMS project).

## 3. JSON formats

| Type | Format | Example |
|---|---|---|
| Property names | camelCase | `displayName` |
| IDs | UUID string | `"7c0e6b8e-..."` |
| Enums | **string**, PascalCase name; integers are rejected | `"Running"`, `"Done"` |
| Calendar date (`DateOnly`) | `yyyy-MM-dd`, in the **user's** timezone | `"2026-11-20"` |
| Time of day (`TimeOnly`) | `HH:mm`, 24-hour, user's local time | `"07:00"` |
| Timestamp (`DateTimeOffset`) | ISO-8601, stored and returned in UTC | `"2026-11-20T01:35:00+00:00"` |
| Weekday | `System.DayOfWeek` name | `"Monday"` |
| Timezone | IANA ID only (`"Asia/Kolkata"`, `"UTC"`), not Windows IDs | |

Code: `HabitLoop.Shared.Json.HabitLoopJson` (use `HabitLoopJson.Options` for events and HTTP clients).

## 4. Shared enums (`HabitLoop.Shared.Domain`)

Add new values only **at the end**; never rename.

| Enum | Values |
|---|---|
| `ActivityCategory` | Running, Walking, Cycling, Swimming, Workout, Yoga, Meditation, Sleep, Reading, Hydration, Nutrition, Learning, Other |
| `LogStatus` | Done, Missed |
| `LogSource` | Manual, Wearable |
| `FrequencyType` | Daily, SpecificDays, TimesPerWeek |
| `Visibility` | Public, Private |
| `RecommendationType` (in `Events`) | Timing, Frequency, WeakWeekday, Challenge, Community |
| `ScheduleChangeReason` (in `Events`) | User, Recommendation |

Service-local enums (only one service uses them): `CommunityRole` Owner/Member, `InviteStatus` Pending/Accepted/Declined,
`ConnectionStatus` Connected/Disconnected, `RawEventStatus` Received/Processed/Rejected, `RecommendationStatus` New/Accepted/Dismissed.

## 5. HTTP headers

| Header | Direction | Meaning |
|---|---|---|
| `Authorization: Bearer <jwt>` | client → API | Login token (from register/login) |
| `X-Community-Id: <uuid>` | client → API | Active community (tenant). Required on `[RequiresCommunity]` endpoints (Challenge `/api/challenges/*`, `/api/invites/*`; Analytics leaderboard). |
| `X-Correlation-Id: <id>` | both ways, and service → service | Sent or created at the first service, echoed in the response, copied to outgoing calls and to `EventEnvelope.correlationId`. Logged as `CorrelationId`. Max 64 chars `[A-Za-z0-9-_]`. |
| `X-HL-Signature: sha256=<hex>` | partner → webhook | HMAC, see events.md §6 |
| `X-HL-Timestamp: <unix seconds>` | partner → webhook | Part of the signed string |

## 6. Authentication (JWT)

- Only the **User Service** issues tokens. **Every** service validates them with the same settings.
- Algorithm HS256. Issuer `habitloop`, audience `habitloop`, lifetime 1440 min (24 h). Key ≥ 32 chars from `Jwt__Key`.
- Claims: `sub` = user ID (UUID), `email`, `name` = display name, `jti`.
- Read the user with `ICurrentUser.UserId`. **Never** take the acting user's ID from the body or route.
- `/internal/*` endpoints are `[AllowAnonymous]`. They are protected by the network (see §8). Internal calls that act for a user pass `userId` explicitly.

## 7. Tenancy (community)

- Personal data (habits, logs, own analytics, integrations, recommendations) is filtered by `userId` from the JWT.
- Community data (challenges, participants, invites, challenge leaderboards) needs `X-Community-Id`.
  - Header missing or not a UUID → **400**.
  - User is not a member of that community → **403**. (Demo: a crafted call with another community's ID.)
  - A challenge/invite ID that belongs to a different community → **404** (EF global query filter hides it).
- Challenge Service: middleware checks membership; EF global query filter `CommunityId == active` on tenant tables.
- Other services check membership through `GET /internal/communities/{communityId}/members/{userId}` (cache ≤ 60 s, Polly retry + circuit breaker).

## 8. Services, ports and names

All containers listen on **8080**. The same DNS name works locally (Docker network) and on AWS (ECS Service Connect, namespace `habitloop.local`).

| Service | DNS name : port | Local host port (Swagger) | Database | ALB/nginx paths |
|---|---|---|---|---|
| User | `user-service:8080` | 5001 | `users_db` | `/api/auth/*`, `/api/users/*` |
| Activity | `activity-service:8080` | 5002 | `activity_db` | `/api/habits/*`, `/api/activity/*` |
| Challenge | `challenge-service:8080` | 5003 | `challenge_db` | `/api/communities/*`, `/api/challenges/*`, `/api/invites/*` |
| Integration | `integration-service:8080` | 5004 | `integration_db` | `/api/integrations/*`, `/api/webhooks/*` |
| Analytics | `analytics-service:8080` | 5005 | DynamoDB `habitloop-analytics` | `/api/analytics/*` |
| Recommendation | `recommendation-service:8080` | 5006 | `recommendation_db` | `/api/recommendations/*` |
| Event router (local only) | `event-router:8080` | 5010 | – | – |
| nginx (local "CloudFront + ALB") | – | **8080** | – | `/` and `/api/*` |
| Postgres (local) | `postgres:5432` | 5432 | user `habitloop` | – |
| DynamoDB Local | `dynamodb-local:8000` | 8000 | – | – |

- `/internal/*` is **never** routed by nginx or the ALB, so only other HabitLoop containers can reach it.
- Every service exposes `GET /health` (process up, used by ALB/ECS), `GET /health/ready` (also checks its DB),
  `GET /openapi/v1.json` and Swagger UI at `/swagger`.

## 9. Configuration keys (environment variables)

Non-secret values come from compose `environment:` locally and from the ECS task definition on AWS.
Secrets come from `.env` locally and **Secrets Manager** on AWS.

| Key | Used by | Example (local) | Secret? |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | all | `Local` (compose), `Production` (AWS) | no |
| `ConnectionStrings__Default` | all except Analytics | `Host=postgres;Port=5432;Database=users_db;Username=habitloop;Password=...` | **yes** |
| `Jwt__Key` | all | from `JWT_SECRET` | **yes** |
| `Jwt__Issuer`, `Jwt__Audience`, `Jwt__ExpiryMinutes` | all | `habitloop`, `habitloop`, `1440` | no |
| `Database__MigrateOnStartup` | EF services | `true` | no |
| `Database__Host`, `Database__Port`, `Database__Name`, `Database__SslMode` | EF services (AWS) | RDS endpoint, `5432`, `users_db`, `Require` (default). Used only when `ConnectionStrings__Default` is empty | no |
| `Database__Username`, `Database__Password` | EF services (AWS) | from the RDS-managed secret's `username` / `password` fields | **yes** |
| `Swagger__Enabled` | all | `true` | no |
| `Serilog__PlainText` | all | `false` (JSON); `true` in Development | no |
| `Services__UserService` | Activity, Analytics, Recommendation | `http://user-service:8080` | no |
| `Services__ActivityService` | Recommendation | `http://activity-service:8080` | no |
| `Services__ChallengeService` | Activity, Analytics, Recommendation | `http://challenge-service:8080` | no |
| `EventBus__Mode` | publishers | `Local` or `EventBridge` | no |
| `EventBus__LocalRouterUrl` | publishers (local) | `http://event-router:8080` | no |
| `EventBus__BusName` | publishers (AWS) | `habitloop-bus` | no |
| `Sqs__QueueUrl` | consumers (AWS) | `https://sqs.ap-south-1.amazonaws.com/<acct>/habitloop-activity-queue` | no |
| `AWS__Region` | AWS SDK users | `ap-south-1` | no |
| `DynamoDb__ServiceUrl` | Analytics | `http://dynamodb-local:8000` (empty on AWS) | no |
| `DynamoDb__TableName` | Analytics | `habitloop-analytics` | no |
| `DynamoDb__CreateTableOnStartup` | Analytics (local only) | `true` locally, `false` on AWS (table made in the console) | no |
| `DynamoDb__Mode` | Analytics, optional | `DynamoDb` (default) or `InMemory` (tests / a quick run without DynamoDB) | no |
| `Recommendations__BackgroundEnabled`, `__PollInterval`, `__QuietPeriod` | Recommendation, optional | `true`, `00:00:15`, `00:00:10` | no |
| `DEMO_PASSWORD`, `HABITLOOP_URL` | seed tool | from `.env`; `http://localhost:8080` (compose: `http://nginx`) | password: **yes** |
| `Webhooks__MockWearable__Secret` | Integration, mock-wearable tool | from `WEBHOOK_SECRET` | **yes** |
| `Integration__SelfBaseUrl` | Integration (simulate button posts to its own webhook) | `http://localhost:8080` | no |
| `Sqs__MaxMessages`, `Sqs__WaitTimeSeconds` | consumers (AWS), optional | `10`, `20` (long polling) | no |
| `Router__Targets__<service>` | event-router (local only) | `Router__Targets__activity-service=http://activity-service:8080` | no |
| `Router__MaxRetries`, `Router__RetryDelay` | event-router (local only), optional | `3`, `00:00:01` (doubles each retry) | no |
| `EVENT_BUS_NAME` | Partner Event Lambda (Lambda environment variable) | `habitloop-bus` | no |
| `WEBHOOK_SECRET`, `MOCK_WEARABLE_URL` | mock-wearable tool | from `.env`; `http://localhost:8080` (compose: `http://nginx`) | secret: **yes** |

On AWS, no access keys are configured: the AWS SDK uses the ECS task role.
The `Database__*` parts: on AWS the connection string is built from them
(`HabitLoop.Shared.Persistence.DatabaseConnection`), because RDS keeps the master password in a Secrets Manager
secret with separate `username`/`password` fields, and ECS injects one field per variable.
`EventBus__Mode` defaults to `None` (nothing sent, only logged) when it isn't set, so set it on every publisher.

## 10. Logging

- Serilog, one JSON object per line on stdout (`RenderedCompactJsonFormatter`). Docker logs locally, CloudWatch Logs on ECS.
- Every line has `Service` and (inside a request) `CorrelationId`.
- Event-style messages start with a fixed word so CloudWatch metric filters can match them:
  `UserRegistered`, `LoginSucceeded`, **`LoginFailed`** (the auth alarm counts this, don't rename),
  `EventPublished`, `EventHandled`, **`EventFailed`** (publish or handler failure; alarm candidate),
  **`WebhookSignatureInvalid`** (don't rename these two). Also: `EventAccepted`, `EventDelivered`, `EventRetry`,
  `EventSkipped` (router); `PartnerEventNormalized`, `PartnerEventRejected` (router and Lambda);
  `WebhookReceived`, `WebhookDuplicate`, `WebhookRejected`, `RawEventStatusChanged` (Integration);
  `ActivityLogged`, `WearableActivityLogged`, `WearableEventUnmatched`, `WearableEventBelowTarget` (Activity);
  `TenantAccessDenied` (Challenge: a 403 tenant check).
  Also: `EventDuplicate` (Analytics, Recommendation); `RecommendationsRefreshed`, `RecommendationAccepted`,
  `RecommendationDismissed`, `RecommendationsConflict`, `RecommendationsSkipped`, `RecommendationsFailed`,
  **`RecommendationWorkerFailed`** (alarm candidate) (Recommendation).
- Never log passwords, tokens or secrets.

## 11. Code layout per service

```
src/Services/<Name>Service/
  Controllers/   Contracts/ (DTOs)   Domain/ (entities)   Data/ (DbContext + Migrations)   Services/ (logic)
  Program.cs     Dockerfile          appsettings.json
```
`Program.cs` calls `builder.AddHabitLoopDefaults("<Name>Service")` and `app.UseHabitLoopDefaults("<Name>Service")`,
then `await app.MigrateDatabaseAsync<TDbContext>()`. Tables use snake_case (`EFCore.NamingConventions`).
Package versions only in `Directory.Packages.props`.
