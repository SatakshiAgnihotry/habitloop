# HabitLoop: scope, assumptions and trade-offs

## 1. In scope (built and tested)

| Case study area | What was built |
|---|---|
| Microservices | 6 .NET 10 services (User, Activity, Challenge, Integration, Analytics, Recommendation), a database per service, REST + events |
| Multi-tenancy | Tenant = community. `X-Community-Id` + membership middleware (403) + EF Core global query filters; tenant ID first in DynamoDB keys; public/private communities **and** challenges, invite codes and invites |
| External integration | A simulated partner ("Mock Wearable") with HMAC-signed webhooks, raw-event store, a Lambda normalizer, duplicate protection, rejected events with reasons |
| Event-driven flow | EventBridge bus + rules → SQS queues with DLQs → idempotent consumers; the same handlers locally through an event-router |
| Analytics | Streaks, completion %, by hour/weekday, challenge leaderboards, community cohorts (DynamoDB) |
| Recommendations | Timing, frequency, weak weekday (required) + challenges and communities to join (bonus); Accept changes the habit or joins |
| Frontend | SvelteKit (runes) + a Stencil component library; every route of the plan + a profile page; community switcher; live-ish dashboard |
| AWS | VPC with 3 tiers in 2 AZs, NAT, endpoints, SGs, NACLs; ECR; ECS Fargate + Service Connect + auto scaling; ALB; RDS; DynamoDB; EventBridge; SQS; Lambda; S3 + CloudFront; Secrets Manager; IAM per service; CloudWatch logs, dashboard, alarms, SNS |
| Docs and tooling | OpenAPI per service, Postman collection, Docker Compose for the whole app, seed data, console guide, diagram |
| Tests | The end-to-end flow is checked with the Postman collection (Newman) and by hand on AWS (docs/WALKTHROUGH.md) |

## 2. Out of scope (on purpose)

- **Real wearable partners** (Fitbit, Garmin, Apple Health) and OAuth with them. The Mock Wearable uses the same shape
  of integration (signed webhook → raw event → normalizer), so a real partner would be a new provider entry plus a
  mapping in the normalizer.
- **Custom domain and our own TLS certificate.** CloudFront's `*.cloudfront.net` certificate gives HTTPS to the
  browser; CloudFront → ALB is HTTP inside AWS (see §4).
- **Infrastructure as code** (CloudFormation/Terraform/CDK). The setup is done by hand in the console, as the
  assignment asks, with the JSON pieces (IAM, task definitions, patterns, dashboard) kept in `docs/aws/`.
- **CI/CD pipeline.** Images are built with Docker Compose on the laptop and pushed to ECR with the repository's push commands.
- Email verification, password reset, refresh tokens, account deletion, admin screens, push notifications, mobile apps.
- AI/ML recommendations: the rules are statistics you can explain ("8 of your last 10 runs were before 8 am").

## 3. Trade-offs (and why)

| Decision | Chosen | Instead of | Why |
|---|---|---|---|
| Databases | **One RDS instance**, a database per service | One instance per service | Same data ownership per service; ~1/5 of the cost. Services never read each other's database |
| RDS availability | **Single-AZ** (subnet group in 2 AZs) | Multi-AZ | Halves the cost for a short demo. Switching to Multi-AZ is one setting |
| NAT | **One NAT Gateway** in AZ a | One per AZ | Saves ~$1.4/day. If AZ a fails, tasks in AZ b lose outbound internet (AWS APIs) |
| Gateway | **ALB path rules** | An API gateway container (Ocelot) | The case study asks for an ALB; one less container to run |
| Discovery | **ECS Service Connect** | Eureka / Cloud Map DNS only | AWS-native; the same service names as Docker Compose; adds retries and metrics in its proxy |
| Config | **Task-definition environment variables** + Secrets Manager | Kubernetes ConfigMaps/Secrets | The case study's "ConfigMaps" is a Kubernetes term; this is the ECS equivalent |
| Live updates | **Polling every 10 s** + refresh after your own action | Server-Sent Events / WebSockets | Simple, works on static hosting and through CloudFront and the ALB |
| Forms | **Browser-side forms** calling the API | SvelteKit form actions | Form actions need a Node server; the site is static on S3 |
| Login token | **localStorage**, 24 h, no refresh token | httpOnly cookie | Simple for an SPA on another origin path. Trade-off: an XSS bug could read the token; the site has no user HTML rendering and no third-party scripts except Google Fonts |
| Events | **Publish after save, failures logged** (`EventFailed` alarm) | Transactional outbox | Simpler. Known gap: if EventBridge is down at that moment, that one event is lost (the user's action still succeeds) |
| Analytics totals | **Worked out on read** from per-day items | Counters updated on write | No races between events that arrive in parallel or out of order |
| Recommendations | Rules on open/refresh **and** in the background after events | Only on request | Suggestions stay fresh; a unique index stops duplicates across tasks |
| Wearable time | Log time = the workout's end time; a past day ticked by hand = 12:00 local with no "hour" | – | Timing suggestions only learn from real times |
| Task size | 0.25 vCPU / **1 GB** | 0.5 GB | Room for .NET plus the Service Connect proxy (~$0.35/day more) |
| DB credentials | Services build the connection string from parts; user/password from the **RDS-managed secret** | Hand-made connection-string secrets | RDS owns and can rotate the password; no password typed anywhere |

## 4. Assumptions

- A user belongs to **many** communities and picks one active community at a time; habits belong to the user, not
  to a community, and can be linked to challenges in any community the user is in.
- Unmarked past days count as **Missed** in analytics.
- Times are shown and grouped in the user's own timezone (IANA ID from the browser at registration).
- The partner signs each webhook with a shared secret and a timestamp; anything older than 5 minutes is refused.
- CloudFront → ALB over **HTTP**: traffic stays on the AWS network, and the ALB accepts only CloudFront's
  origin-facing addresses. With a custom domain, the next step would be an ACM certificate on the ALB, HTTPS to the
  origin and a secret origin header checked by the ALB rules (the prefix list allows *any* CloudFront distribution,
  not only ours).
- All services use the RDS master user (each one only touches its own database). A production setup would give each
  service its own Postgres user with rights on its database only.
- `/internal/*` endpoints have no authentication; they're reachable only inside `habitloop-ecs-sg` (never routed by the
  ALB). A production setup could add service-to-service auth (for example Service Connect TLS + tokens).

## 5. Known limitations

- Analytics uses a habit's **current** schedule for its whole history (a schedule change re-colours old days).
- A habit **rename** doesn't reach Analytics (it keeps the name from `habit.created`).
- The "accepted recommendations" counter could count one Accept twice if Analytics crashes in the middle of that event.
- One lost event when EventBridge is unreachable at publish time (see §3, outbox).
- The RDS-managed secret rotates on a schedule; tasks read it at start-up, so after a rotation a **force new
  deployment** is needed (the troubleshooting table in the guide says so).
- The in-memory DynamoDB twin (`DynamoDb__Mode=InMemory`) is only for a quick run without DynamoDB.
- Fonts come from Google Fonts (falls back to system fonts if blocked).
- The Free plan / spend-limit policy on new AWS accounts can block creating resources (guide step 0).

## 6. Cost (ap-south-1, everything running)

| Item | Per day (approx.) |
|---|---|
| NAT Gateway (hourly + a little data) | $1.4 |
| 6 Fargate tasks, 0.25 vCPU / 1 GB | $2.4 |
| ALB | $0.6 |
| RDS db.t4g.micro + 20 GB gp3 | $0.6 |
| Public IPv4 addresses (NAT, ALB) | $0.4 |
| CloudFront, S3, DynamoDB on-demand, SQS, EventBridge, Lambda, Secrets (3), CloudWatch | < $0.5 |
| **Total** | **about $5–6** |

Plan: build and test locally (free), deploy on AWS only for testing, screenshots and the recording, then tear down.
Expected total: **about $15–25**, covered by the account credits. A `Habitloop-budget` alert ($10 a month) is set first, so any spend is noticed early.

## 7. Clean-up order

Hourly costs first: CloudFront (disable, delete) → ECS services, cluster, Cloud Map namespace → ALB and target groups →
NAT Gateway and its Elastic IP → RDS (no final snapshot) → Lambda, EventBridge rules and bus, SQS → DynamoDB → ECR →
S3 (empty, delete) → CloudWatch dashboard, alarms, log groups, SNS → VPC endpoints, then the VPC → secrets (force
delete) → IAM roles → budget last. Details: `docs/AWS_DEPLOYMENT_GUIDE.md` → Teardown.
