# HabitLoop architecture

HabitLoop is a multi-tenant habit tracker: users track habits, join public or private challenges in communities, and
connect a (simulated) wearable whose workouts log habits automatically. It is built as six .NET 10 microservices, one
AWS Lambda and a static SvelteKit site, deployed on AWS in **ap-south-1 (Mumbai)**.

Live site: **https://dy4b62qmjjxaz.cloudfront.net**

Related documents: [Component_Description.md](Component_Description.md) (every component and its settings),
[contracts/](contracts/README.md) (API, events, database), [Scope_and_Assumptions.md](Scope_and_Assumptions.md),
[AWS_DEPLOYMENT_GUIDE.md](AWS_DEPLOYMENT_GUIDE.md), [network-architecture.png](network-architecture.png) (source: [.drawio](network-architecture.drawio)).

![HabitLoop AWS network architecture](network-architecture.png)

## 1. Overview

```
                    ┌───────────────────────────── AWS ap-south-1 ─────────────────────────────────────────┐
Browser ──HTTPS──► CloudFront ──/*─────► S3 habitloop-frontend-*  (private, Origin Access Control)        │
Wearable webhook ─►  (one URL) ──/api/*─► ALB habitloop-alb  (public subnets, CloudFront IPs only)         │
                    │                       │ 7 path rules                                                 │
                    │                       ▼                                                              │
                    │   ECS Fargate, private app subnets, Service Connect namespace habitloop.local        │
                    │   User · Activity · Challenge · Integration · Analytics · Recommendation             │
                    │      │            │           │            │           │              │            │
                    │      └── RDS PostgreSQL 18 (private DB subnets, one database per service) ─┘       │
                    │                                                    DynamoDB habitloop-analytics     │
                    │                                                                                    │
                    │   PutEvents ─► EventBridge habitloop-bus ─5 rules─► SQS queues (+DLQs) ─► services │
                    │                         └─► Lambda habitloop-partner-event-processor ─► bus        │
                    │   CloudWatch Logs · metrics · dashboard · 8 alarms ─► SNS email                    │
                    │   Secrets Manager · ECR · IAM role per service                                     │
                    └────────────────────────────────────────────────────────────────────────────────────┘
```

## 2. Components and data ownership

| Component | Responsibility | Data store |
|---|---|---|
| **User Service** | Register, login (BCrypt, issues JWTs), profile: timezone, interests, last active community | RDS `users_db` |
| **Activity Service** | Habits and schedule rules (daily / specific days / N per week, preferred time, target), Done/Missed logs, "today", habit↔challenge links; turns normalized wearable events into logs | RDS `activity_db` |
| **Challenge Service** | Communities (the tenants), memberships, invite codes, challenges, participants, invites; enforces tenant isolation | RDS `challenge_db` |
| **Integration Service** | Partner catalogue, device connections, signed webhook, raw partner events and their status | RDS `integration_db` |
| **Analytics Service** | Streaks, completion %, by hour / weekday, challenge leaderboards, community cohorts; fed by events | DynamoDB `habitloop-analytics` |
| **Recommendation Service** | Rule-based suggestions with Accept / Dismiss | RDS `recommendation_db` |
| **Partner Event Lambda** | Validates, enriches and normalizes partner events (units, categories, device types) | – |
| **Website** | SvelteKit 2 (Svelte 5 runes) SPA using a Stencil Web Component library | S3 (static files) |

A service never reads another service's database. When it needs another service's data it calls that service's API
(synchronous) or reacts to its events (asynchronous). One RDS instance holds the five databases (cost choice; see
[Scope_and_Assumptions.md](Scope_and_Assumptions.md) §3).

## 3. Request path

1. The browser loads the site from **CloudFront** (HTTPS on `*.cloudfront.net`). The default behaviour serves the
   private S3 bucket through Origin Access Control; the CloudFront Function `habitloop-spa-rewrite` sends paths without
   a file extension to `/index.html`, so deep links work.
2. The site calls `/api/*` on the same origin (no CORS, no API URL to configure). That CloudFront behaviour has
   caching disabled, forwards all headers (`Authorization`, `X-Community-Id`, `X-Correlation-Id`, webhook signature)
   and sends the request to the **ALB** over HTTP inside AWS.
3. The ALB (public subnets) accepts port 80 only from the CloudFront origin-facing prefix list and routes by path to one
   of six target groups (`/api/auth/*` and `/api/users/*` → User, `/api/habits*` → Activity, and so on). Anything else,
   including `/internal/*` and `/swagger`, gets a 404 JSON answer.
4. Each **ECS Fargate** service (private app subnets, no public IP) runs one task by default. Services call each other
   by name, for example `http://user-service:8080`, through **ECS Service Connect** (namespace `habitloop.local`):
   the same names Docker Compose uses locally. Those calls carry the correlation ID and use Polly retry, circuit
   breaker and timeouts.

Every answer has the shape `{ success, message, data, errors }` with proper status codes
([contracts/conventions.md](contracts/conventions.md)).

## 4. Event-driven path

Publishers call `PutEvents` on the classic EventBridge bus **`habitloop-bus`**. Five rules match on `detail-type` and
deliver to one consumer each:

| Rule | Event types | Target |
|---|---|---|
| `habitloop-rule-partner-received` | `partner.event.received` | Lambda (retry 1 h / 3 attempts, DLQ `habitloop-partner-events-dlq`) |
| `habitloop-rule-to-activity` | `partner.event.normalized` | `habitloop-activity-queue` |
| `habitloop-rule-to-integration` | `partner.event.normalized`, `partner.event.rejected` | `habitloop-integration-queue` |
| `habitloop-rule-to-analytics` | `habit.created`, `habit.schedule.changed`, `habit.archived`, `activity.logged`, `challenge.joined`, `recommendation.accepted` | `habitloop-analytics-queue` |
| `habitloop-rule-to-recommendation` | `habit.schedule.changed`, `habit.archived`, `activity.logged`, `challenge.joined` | `habitloop-recommendation-queue` |

- Each queue: visibility 60 s, long polling 20 s, SSE-SQS, a dead-letter queue after 5 receives (kept 14 days).
  Queue policies allow only rules on `habitloop-bus` to send.
- Services consume their queue with a long-polling background consumer and call the same handler used locally.
- **At-least-once delivery, so every consumer is idempotent:** the Postgres services insert the event ID into
  `processed_events` in the same transaction as the change; Analytics writes a conditional marker item and makes
  every write conditional on the event time, so duplicates and late, older events never overwrite newer data.
- Event envelope, payloads and the routing table: [contracts/events.md](contracts/events.md).

## 5. Multi-tenancy (tenant = community)

- A user can belong to several communities and picks the active one in the site header. Community-scoped calls send it
  as `X-Community-Id`.
- **Challenge Service:** middleware checks that the JWT's user is a member of that community (403 if not), and EF Core
  global query filters add the community condition to every challenge, participant and invite query (another
  community's challenge is a 404).
- **Analytics:** community data is stored under keys that start with the community
  (`COMMUNITY#<id>#CHALLENGE#<id>`); membership is checked through the Challenge Service before leaderboards or cohorts
  are returned.
- **Personal data** (habits, logs, devices, own analytics, recommendations) is always filtered by the user ID from the
  JWT, never from the request body.
- Communities and challenges are each public (join freely) or private (invite code / invite only).

## 6. Security

| Layer | Control |
|---|---|
| Network | VPC `10.0.0.0/16` in 2 AZs with three tiers: public (ALB, NAT Gateway), private app (ECS tasks, outbound only via NAT), private DB (RDS, local routes only). S3 and DynamoDB gateway endpoints |
| Security groups | `habitloop-alb-sg`: 80 from the CloudFront prefix list · `habitloop-ecs-sg`: 8080 from the ALB SG and from itself · `habitloop-rds-sg`: 5432 from the ECS SG |
| NACLs | One per tier (public, app, DB); the DB tier only exchanges 5432 / ephemeral ports with the app subnets |
| Transport | HTTPS from the browser to CloudFront (`*.cloudfront.net` certificate); CloudFront → ALB stays inside AWS |
| Identity | JWT (HS256, 24 h) issued by the User Service and validated by every service; BCrypt password hashes |
| Partner webhook | HMAC-SHA256 signature over timestamp + body, 5-minute window, constant-time compare; duplicates ignored |
| IAM | Execution role (pull images, write logs, read exactly the 3 HabitLoop secrets) and one task role per service with only what it uses, e.g. Analytics: its table and its queue; User Service: no AWS access. The Lambda role: logs + `PutEvents` on `habitloop-bus` |
| Secrets and config | JWT key, webhook secret and the RDS-managed database credentials live in Secrets Manager and are injected by ECS at start-up. Non-secret settings are task-definition environment variables (the ECS equivalent of ConfigMaps), with the same keys as Docker Compose |
| Internal endpoints | `/internal/*` (service-to-service) is never routed by the ALB |

IAM policies and task definitions are kept as files in [aws/](aws/).

## 7. Observability

- **Logs:** every service writes one JSON line per event (Serilog) with `Service` and `CorrelationId` to
  `/ecs/habitloop-<service>` (1 week). The same correlation ID follows a request across services, queues and the
  Lambda, so CloudWatch Logs Insights can trace one wearable workout end to end.
- **Metrics:** ALB, ECS Container Insights, SQS, Lambda, plus log metric filters `LoginFailed`, `EventFailed`,
  `WebhookSignatureInvalid` (namespace `HabitLoop`).
- **Alarms → SNS email (8):** ALB latency, ALB 5xx, login failures, queue depth, DLQ not empty, a service with no running
  task, Lambda errors, failed events. An EventBridge rule on the default bus also emails every stopped (crashed or
  killed) ECS task.
- **Dashboard** `habitloop-dashboard`: traffic, latency, errors, CPU/memory/tasks per service, queue and DLQ depth,
  Lambda, log counters and the latest warnings.

## 8. Scaling and resilience

- ECS service auto scaling: target tracking on average CPU **60 %**, 1–3 tasks per service (scale-out cooldown 60 s,
  scale-in 300 s).
- Rolling deployments with the circuit breaker and automatic rollback; ALB health checks on `/health` replace
  unhealthy tasks.
- Queues absorb bursts and retry failed messages; poison messages end in a DLQ and raise an alarm.
- Sizes: Fargate 0.25 vCPU / 1 GB per task; RDS PostgreSQL 18 on db.t4g.micro, gp3 20 GiB, Single-AZ, encrypted;
  DynamoDB on-demand with TTL.

## 9. Recommendations

The Recommendation Service applies plain, explainable rules (no ML); every suggestion states why
([contracts/api.md](contracts/api.md) §6):

- **Timing:** at least 8 timed Done logs, and one 2-hour window clearly better than the planned time → move it there.
- **Frequency:** last 3 weeks below 50 % → lower to what the user really does; above 90 % → one more.
- **Weak weekday:** one planned weekday mostly missed while the others are done → swap or drop it.
- **Starter tips for new habits:** a habit younger than 14 days with fewer than 8 Done logs has no history for the
  rules above, so it gets one timing tip (the other typical time of day for its category, e.g. a run planned in the
  morning → try 18:00) and one frequency tip (e.g. daily → start with 3 times a week). An accepted tip is not offered
  again.
- **Interests:** public challenges and communities matching the user's interests or habit categories.

Accept applies the change through the owning service (schedule update in Activity, join in Challenge) and publishes
`recommendation.accepted`. Rules run on request and in the background after the user's events.

## 10. End-to-end flow (case study)

| # | Case study step | How it happens |
|---|---|---|
| 1 | User signs up and creates a habit | User Service issues a JWT; Activity stores the habit and publishes `habit.created` |
| 2 | Joins a challenge, connects a wearable | Challenge Service (tenant checks, `challenge.joined`); Integration stores the device connection |
| 3 | Wearable events received and stored in RDS | Signed webhook → Integration verifies it and stores the raw event (`Received`) in `integration_db` |
| 4 | EventBridge triggers Lambda to validate, enrich, normalize | `partner.event.received` → rule → Lambda → `partner.event.normalized` or `.rejected` (with a reason) |
| 5 | Valid events stored as activity logs | Normalized event → SQS → Activity logs the matching habit Done (source Wearable); Integration marks the raw event `Processed` |
| 6 | Analytics summarizes consistency and progress in DynamoDB | `activity.logged` → Analytics updates streaks, completion and leaderboards |
| 7 | Recommendation suggests better schedules and timing | Rules above; Accept changes the habit's schedule |
| 8 | CloudWatch collects logs, metrics and events | Section 7 |

Step-by-step in the app: [WALKTHROUGH.md](WALKTHROUGH.md).

## 11. Case study requirements → implementation

| Requirement (Session 3) | Implementation |
|---|---|
| S3 for hosting and globally distributing the frontend | Private S3 bucket behind CloudFront (OAC, edge caching, SPA rewrite function) |
| Separate VPC segments for public, application, data | 3 tiers × 2 AZs, route tables per tier, DB tier without internet |
| ALB in public subnets routing to private backends | `habitloop-alb`, 7 path rules → 6 target groups of private Fargate tasks |
| ECS with Auto Scaling | Fargate cluster `habitloop-cluster`, 6 services, CPU target tracking 1–3 tasks |
| ECR private registry | 6 private repositories `habitloop/<service>`, scan on push |
| RDS for transactional data, DynamoDB for analytics | RDS PostgreSQL (5 databases); DynamoDB `habitloop-analytics` |
| EventBridge and Lambda for event processing | `habitloop-bus`, 5 rules, Lambda normalizer, SQS + DLQs |
| Secrets Manager and configuration management | 3 secrets injected by ECS; config as task-definition environment variables |
| Least-privilege IAM roles per service | Task role per service, execution role limited to 3 secrets, Lambda role |
| SGs, NACLs, private subnets, HTTPS/TLS | Section 6 |
| CloudWatch logging, metrics, dashboards, alerts | Section 7 (latency, API failures, auth issues, queue depth, service restarts) |

Sessions 1 and 2 (the six services, SvelteKit routes, Stencil components, form handling, live dashboard updates, the
recommendations page, rune-based state) are described in [../README.md](../README.md) and
[../frontend/README.md](../frontend/README.md).

## 12. Trade-offs

| Decision | Why | Cost of it |
|---|---|---|
| One RDS instance, a database per service | Same data ownership at a fraction of the cost | Shared instance limits; single master user |
| Single-AZ RDS, one NAT Gateway | Cost for a demo deployment | No automatic DB failover; AZ-a outage cuts outbound internet for AZ-b tasks |
| ALB path rules instead of an API gateway container | The case study asks for an ALB; one less service to run | Routing lives in ALB rules, not code |
| Publish after save (no outbox) | Simpler; failures are logged and alarmed (`EventFailed`) | An event can be lost if EventBridge is unreachable at that moment |
| Polling (10 s) instead of WebSockets | Works with static hosting and CloudFront | Up to 10 s delay on other users' changes |
| Analytics totals computed on read from per-day items | No races between parallel or out-of-order events | Slightly more read work |

More in [Scope_and_Assumptions.md](Scope_and_Assumptions.md).

## 13. Local vs AWS

| Concern | Docker Compose (local) | AWS |
|---|---|---|
| Entry point | `nginx` (site + the same `/api/*` path rules) on http://localhost:8080 | CloudFront + ALB |
| Services | 6 containers, Docker DNS names | 6 ECS Fargate services, Service Connect names |
| PostgreSQL | `postgres:17-alpine` with the 5 databases | RDS PostgreSQL 18 |
| DynamoDB | `amazon/dynamodb-local` | DynamoDB on-demand |
| EventBridge + SQS + Lambda | `event-router` container: same routing table, runs the same normalizer code as the Lambda, retries delivery | EventBridge bus, SQS queues + DLQs, Lambda |
| Secrets and config | `.env` → environment variables | Secrets Manager + task-definition environment variables |

The services contain no AWS-specific branches: the event bus and queue consumer are chosen by configuration
(`EventBus__Mode`).
