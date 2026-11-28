# HabitLoop: component description

For each component: **what it does** in HabitLoop, **why** it was chosen, and **how it's set up**. Names match the
AWS console (`habitloop-*`, region ap-south-1) and the files in `docs/aws/`. The diagram is in
`docs/network-architecture.png` (source: `docs/network-architecture.drawio`).

## 1. Application components

| Component | What it does | Built with | Data |
|---|---|---|---|
| **User Service** | Register, login, profile (timezone, interests, last active community). The only service that issues JWTs. | ASP.NET Core 10, EF Core, BCrypt | RDS `users_db` |
| **Activity Service** | Habits, schedules (daily / specific days / N per week, preferred time), Done/Missed logs, "today", habit↔challenge links. Turns normalized wearable events into logs. | ASP.NET Core 10, EF Core | RDS `activity_db` |
| **Challenge Service** | Communities (the **tenants**), memberships, invite codes, challenges, participants, invites. Tenant middleware (403) + EF global query filters. | ASP.NET Core 10, EF Core | RDS `challenge_db` |
| **Integration Service** | Partner catalogue, device connections, the **signed webhook** (HMAC-SHA256 + timestamp), raw events and their status, the Simulate button. | ASP.NET Core 10, EF Core | RDS `integration_db` |
| **Analytics Service** | Streaks, completion %, by-hour and by-weekday stats, challenge leaderboards, community cohorts. Fed by events. | ASP.NET Core 10, AWS SDK | DynamoDB `habitloop-analytics` |
| **Recommendation Service** | Rule-based suggestions (timing, frequency, weak weekday, challenges, communities) with Accept / Dismiss; background re-runs after events. | ASP.NET Core 10, EF Core | RDS `recommendation_db` |
| **Partner Event Lambda** | Validates, enriches and normalizes partner events (units, categories, device types); emits normalized or rejected. | .NET 10 Lambda, AWS SDK | – |
| **Shared libraries** | `HabitLoop.Contracts` (events, enums, partner format, normalizer; no ASP.NET) and `HabitLoop.Shared` (ApiResponse, errors, JWT, correlation ID, event buses, SQS consumer, Polly clients, tenancy helpers). | .NET 10 | – |
| **Website** | SvelteKit 2 (Svelte 5 runes) SPA + Stencil component library; community switcher; 10 s polling. | Node 24 build, static files | – |
| **Local stand-ins** | `event-router` (EventBridge + SQS + Lambda), DynamoDB Local, Postgres, nginx (CloudFront + ALB). Only in Docker Compose. | .NET 10, official images | – |

Shared rules for all six services (one place, `AddHabitLoopDefaults`): JSON logs with `Service` and `CorrelationId`,
JWT validation (HS256, issuer/audience `habitloop`), `ApiResponse<T>` for every answer, validation errors as 400,
OpenAPI + Swagger, `/health` and `/health/ready`, EF Core migrations at start-up (with retries).

## 2. AWS components

### 2.1 Network

| Component | Setup | Why |
|---|---|---|
| **VPC** `habitloop-vpc` | 10.0.0.0/16, 2 AZs (1a, 1b), DNS on | Isolated network; 2 AZs because the ALB and the RDS subnet group need them |
| **Public subnets** `habitloop-public-1/2` | 10.0.0.0/24, 10.0.1.0/24; route 0.0.0.0/0 → Internet Gateway | Only the ALB and the NAT Gateway live here |
| **Private app subnets** `habitloop-private-app-1/2` | 10.0.10.0/24, 10.0.11.0/24; route 0.0.0.0/0 → NAT | ECS tasks: no public IPs, outbound only (ECR, Secrets Manager, EventBridge, SQS, CloudWatch) |
| **Private DB subnets** `habitloop-private-db-1/2` | 10.0.20.0/24, 10.0.21.0/24; **local routes only** | The database can't reach or be reached from the internet |
| **Internet Gateway** | attached to `habitloop-vpc` | Internet for the public tier |
| **NAT Gateway** | one, in `habitloop-public-1`, with an Elastic IP | Outbound internet for the tasks. One shared NAT (cost choice; see Scope §3) |
| **Gateway endpoints** | S3 and DynamoDB, on the app route table | Free; DynamoDB traffic stays inside AWS and skips the NAT |
| **Security groups** | `habitloop-alb-sg`: 80 from the **CloudFront origin-facing prefix list** · `habitloop-ecs-sg`: 8080 from `habitloop-alb-sg` and from itself · `habitloop-rds-sg`: 5432 from `habitloop-ecs-sg` | Each tier accepts traffic only from the tier in front of it. Nobody can call the ALB directly |
| **Network ACLs** | `habitloop-nacl-public`, `habitloop-nacl-app`, `habitloop-nacl-db` (rules in the guide, step 2) | A second, subnet-level layer; the DB tier only talks 5432 with the app subnets |

### 2.2 Edge and entry

| Component | Setup | Why |
|---|---|---|
| **CloudFront** | One distribution, HTTPS on `*.cloudfront.net`. Default behaviour → S3 (CachingOptimized, viewer-request function `habitloop-spa-rewrite`); `/api/*` → ALB (CachingDisabled, AllViewer, all methods) | One URL for site + API (no CORS), HTTPS without a domain or certificate, edge caching for the static files |
| **CloudFront Function** `habitloop-spa-rewrite` | Paths without a file extension → `/index.html` | SPA deep links work, and API 403/404 answers are never replaced by the page (unlike a distribution-wide error page) |
| **S3** `habitloop-frontend-<n>` | Private, all public access blocked, SSE-S3; read only by this distribution through **Origin Access Control** | Static hosting with no public bucket. Hashed assets cached 1 year, `index.html` no-cache |
| **ALB** `habitloop-alb` | Internet-facing, public subnets, HTTP 80 listener, 7 path rules → 6 target groups (IP targets, port 8080, health check `/health`), default 404 JSON | Path routing replaces an API gateway container (like Ocelot); health checks drive ECS replacement |

### 2.3 Compute

| Component | Setup | Why |
|---|---|---|
| **ECR** | 6 private repositories `habitloop/<service>`, basic scan on push | Private images close to ECS; vulnerability scan on every push |
| **ECS cluster** `habitloop-cluster` | Fargate only, Container Insights on, Service Connect namespace `habitloop.local` | No servers to patch; per-service metrics |
| **Task definitions** `habitloop-<service>-service` | 0.25 vCPU / 1 GB, port 8080 (`http`), `awslogs` → `/ecs/habitloop-<service>`, environment = config, `secrets` = Secrets Manager ARNs | Small and cheap; config and secrets kept out of the image |
| **ECS services** | 1 desired task each, private app subnets, `habitloop-ecs-sg`, no public IP, rolling deploy with circuit breaker + rollback, attached to their target group, grace period 120 s | Self-healing: a failed task or health check gets replaced |
| **Service Connect** | Each service is client + server, discovery/DNS name = `<service>`, port 8080 | `http://user-service:8080` works on AWS exactly like Docker DNS locally; no Eureka needed |
| **Auto Scaling** | Target tracking on `ECSServiceAverageCPUUtilization` = 60 %, 1–3 tasks, cooldowns 60 s out / 300 s in | Handles load bursts; shown in the demo with a Postman performance run on the login request |
| **Lambda** `habitloop-partner-event-processor` | `dotnet10`, x86_64, 256 MB, 15 s, env `EVENT_BUS_NAME=habitloop-bus`, not in the VPC | The normalizer runs only when a partner event arrives; it needs no network access except EventBridge |

### 2.4 Data and messaging

| Component | Setup | Why |
|---|---|---|
| **RDS PostgreSQL** `habitloop-postgres` | 18.x, db.t4g.micro, 20 GB gp3, Single-AZ, encrypted, not public, subnet group = DB subnets, `habitloop-rds-sg`, backups 1 day. **Master password managed by RDS in Secrets Manager** | One instance, a database per service (`users_db` …): the same isolation as separate servers at a fraction of the cost. 15+ needed for `NULLS NOT DISTINCT` |
| **DynamoDB** `habitloop-analytics` | On-demand, `pk`/`sk` strings, TTL attribute `ttl` | Event-fed counters and per-day items with predictable key lookups; keys start with the user or the community (tenant boundary in the key) |
| **EventBridge** `habitloop-bus` | 5 rules, one per consumer, matching `detail-type`. The Lambda target has a retry policy (1 h, 3 retries) and a DLQ | Decouples publishers from consumers: a service publishes once, rules fan out |
| **SQS** | `habitloop-activity-queue`, `habitloop-integration-queue`, `habitloop-analytics-queue`, `habitloop-recommendation-queue`: visibility 60 s, long polling 20 s, SSE-SQS, DLQ after 5 receives; `habitloop-partner-events-dlq` for the Lambda rule. Access policy: only rules on `habitloop-bus` may send | Services pull at their own pace; automatic retries; failed messages kept 14 days for inspection; queue depth to alarm on |

Event delivery is **at least once**, so every consumer is idempotent: Postgres services insert the event ID into
`processed_events` in the same transaction as the change; Analytics writes a conditional marker item and makes every
write conditional on the event's time.

### 2.5 Security and configuration

| Component | Setup | Why |
|---|---|---|
| **Secrets Manager** | `habitloop/jwt-key`, `habitloop/webhook-secret` (plaintext) and the RDS-managed `rds!db-…` (JSON `username`/`password`) | No secret in code, images, task definitions or git. ECS injects them as environment variables when a task starts |
| **Configuration** | Non-secret settings are **task-definition environment variables** (the ECS equivalent of Kubernetes ConfigMaps): DB host and name, queue URLs, bus name, service URLs, region | Same keys as Docker Compose (`docs/contracts/conventions.md` §9), so the code has no AWS-specific branches |
| **DB connection** | Services build the connection string from `Database__Host`/`Name` + the secret's `username`/`password`, with **SSL required** | Works with the RDS-managed secret as it is (one field per variable) |
| **IAM** | `habitloop-ecs-task-execution-role` (pull images, write logs, read the 3 secrets only); one **task role** per service (Activity, Challenge, Integration, Recommendation: `events:PutEvents` on `habitloop-bus` + their own queue; Analytics: Get/Put/Query/DescribeTable on its table + its queue; User: none); the Lambda role (logs + PutEvents) | Least privilege, scoped to exact ARNs; policy files in `docs/aws/iam/` match the console |
| **Application security** | JWT (HS256, 24 h), BCrypt passwords, HMAC-signed webhooks with a 5-minute window, tenant checks, `/internal/*` never routed by the ALB | Defence in depth on top of the network rules |

### 2.6 Observability

| Component | Setup | Why |
|---|---|---|
| **CloudWatch Logs** | `/ecs/habitloop-<service>` (1 week), `/aws/lambda/habitloop-partner-event-processor`; one JSON line per event with `Service`, `CorrelationId` | Searchable with Logs Insights; one correlation ID follows a request across services, queues and the Lambda |
| **Metric filters** | `LoginFailed`, `EventFailed`, `WebhookSignatureInvalid` → namespace `HabitLoop` | App-level signals from fixed log words |
| **Container Insights** | On for `habitloop-cluster` | CPU, memory and running-task metrics per service |
| **Dashboard** `habitloop-dashboard` | ALB traffic/latency/errors, ECS CPU/memory/tasks, queue + DLQ depth, Lambda, log counters, latest errors | One page for the demo and for troubleshooting |
| **Alarms → SNS** `Habitloop-alerts` (email) | latency, 5xx, login failures, queue depth, DLQ not empty, running tasks, Lambda errors, failed events; plus an EventBridge rule that emails on every stopped (crashed/killed) task | The case study's alarm list: latency, API failures, auth issues, queue depth, service restarts |
| **AWS Budgets** `Habitloop-budget` | $10/month with email alerts | Cost guard on a personal account |
