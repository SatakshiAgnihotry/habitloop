# HabitLoop contracts

These files are the **agreement between the services**: every service, the website and the tests follow them.

| File | What it fixes |
|---|---|
| [conventions.md](conventions.md) | Response shape, status codes, JSON formats, headers, JWT claims, shared enums, service names and ports, config keys |
| [api.md](api.md) | Every public (`/api/*`) and internal (`/internal/*`) endpoint, with request and response bodies |
| [events.md](events.md) | Event envelope, event types, who publishes and who consumes, payloads, partner webhook format |
| [database.md](database.md) | Tables per service (Postgres) and the DynamoDB key design |

The C# versions of the shared parts live in two libraries (split so the Lambda doesn't need ASP.NET Core):
- `src/Shared/HabitLoop.Contracts` (no ASP.NET): `Domain/Enums.cs`, `Domain/Calendar.cs` (`UserTime`, `ScheduleCalendar`,
  shared by Activity, Analytics and Recommendation), `Events/*.cs`, `Json/HabitLoopJson.cs`, `Partners/*.cs`
  (webhook body, HMAC signing, normalizer).
- `src/Shared/HabitLoop.Shared` (ASP.NET services): `Api/ApiResponse.cs`, `Tenancy/HabitLoopHeaders.cs`, `Auth/JwtAuth.cs`,
  `Messaging/*` (event buses, dispatcher, SQS consumer), `Http/InternalServiceClients.cs`, `Persistence/ProcessedEvent.cs`.

Namespaces: `HabitLoop.Shared.Domain`, `HabitLoop.Shared.Events`, ...
If the C# and the docs disagree, that's a bug. Fix both in the same change.
`docs/api/*.openapi.json` is the OpenAPI export of what the services serve.

## How to change a contract

1. Change is really needed? Prefer adding (a new optional field, a new endpoint) over renaming or removing.
2. Update the contract file **and** the matching C# in `HabitLoop.Shared` (if any).
3. Update the OpenAPI export (`docs/api/`) and the Postman collection if an endpoint changed.
