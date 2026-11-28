# HabitLoop

**A multi-tenant habit tracker with communities, challenges, a simulated wearable, analytics and recommendations.**
NAGP Case Study 3: "HabitLoop: A Multi-Tenant Activity Platform with External Integrations".

**Github:** https://github.com/SatakshiAgnihotry/habitloop

**Demo Video:** https://nagarro-my.sharepoint.com/:v:/p/satakshi_agnihotri/IQANYvAICHozQ5Dzb0QthnAIAY7-vgvBNjU5jo--63z1Mww?nav=eyJyZWZlcnJhbEluZm8iOnsicmVmZXJyYWxBcHAiOiJTdHJlYW1XZWJBcHAiLCJyZWZlcnJhbFZpZXciOiJTaGFyZURpYWxvZy1MaW5rIiwicmVmZXJyYWxBcHBQbGF0Zm9ybSI6IldlYiIsInJlZmVycmFsTW9kZSI6InZpZXcifX0%3D&e=QGHg8i

**AWS deployment:** was live at https://dy4b62qmjjxaz.cloudfront.net (ap-south-1). It was torn down on 29 Nov 2026
after the evaluation to stop costs, so the link no longer works.

| | |
|---|---|
| Backend | 6 .NET 10 microservices (ASP.NET Core Web API, EF Core + PostgreSQL, DynamoDB) and one AWS Lambda |
| Frontend | SvelteKit 2 (Svelte 5 runes) + a Stencil Web Component library, built as a static site |
| AWS | VPC (3 tiers, 2 AZs), ECS Fargate + Service Connect + auto scaling, ALB, ECR, RDS PostgreSQL 18, DynamoDB, EventBridge, SQS, Lambda, S3 + CloudFront, Secrets Manager, IAM, CloudWatch + SNS |
| Local | Docker Compose for the whole system, with local stand-ins for EventBridge/SQS/Lambda, DynamoDB and CloudFront/ALB |

## Documentation

| Document | Contents |
|---|---|
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Architecture: request and event paths, tenancy, security, observability, scaling, requirement mapping |
| [docs/Component_Description.md](docs/Component_Description.md) | Every component: what it does, why it was chosen, how it is configured |
| [docs/network-architecture.png](docs/network-architecture.png) ([.drawio source](docs/network-architecture.drawio)) | Network diagram: VPC tiers, security groups, edge, data and event services |
| [docs/AWS_DEPLOYMENT_GUIDE.md](docs/AWS_DEPLOYMENT_GUIDE.md) | Step-by-step AWS console setup, troubleshooting, screenshot checklist, teardown |
| [docs/screenshots/](docs/screenshots/README.md) | AWS console and application screenshots, by service |
| [docs/WALKTHROUGH.md](docs/WALKTHROUGH.md) | The case study's 8 end-to-end steps, done in the app, with what happens behind each click |
| [docs/Scope_and_Assumptions.md](docs/Scope_and_Assumptions.md) | Scope, trade-offs, assumptions, known limitations, cost |
| [docs/contracts/](docs/contracts/README.md) | API, event and database contracts the services are built against |
| [docs/api/](docs/api/) · [postman/](postman/HabitLoop.postman_collection.json) | OpenAPI document per service and the Postman collection |

## Architecture in short

```
Browser ─HTTPS─► CloudFront ─/*─────► S3 (static site, Origin Access Control)
Wearable ──────►  (one URL) ─/api/*─► ALB (public subnets, CloudFront only) ─► ECS Fargate services (private subnets)
                                                                                 ├─► RDS PostgreSQL (DB per service)
                                                                                 ├─► DynamoDB (Analytics)
                                      services ─► EventBridge habitloop-bus ─► SQS queues (+DLQs) ─► services
                                                        └─► Lambda (normalize partner events) ─► habitloop-bus
```

| Service | Owns | Store | Paths |
|---|---|---|---|
| **User** | users, profiles; issues JWTs | RDS `users_db` | `/api/auth/*`, `/api/users/*` |
| **Activity** | habits, schedules, Done/Missed logs, habit↔challenge links | RDS `activity_db` | `/api/habits*`, `/api/activity/*` |
| **Challenge** | communities (= tenants), memberships, challenges, invites; tenant isolation | RDS `challenge_db` | `/api/communities*`, `/api/challenges*`, `/api/invites*` |
| **Integration** | device connections, signed webhook, raw partner events | RDS `integration_db` | `/api/integrations*`, `/api/webhooks/*` |
| **Analytics** | streaks, completion %, leaderboards, cohorts (from events) | DynamoDB `habitloop-analytics` | `/api/analytics/*` |
| **Recommendation** | timing / frequency / weekday rules, starter tips for new habits, challenges and communities to join | RDS `recommendation_db` | `/api/recommendations*` |
| Partner Event **Lambda** | validates and normalizes partner events (miles → km, `run` → Running) | – | – |

- **Tenancy:** the tenant is a community. Community calls carry `X-Community-Id`; the Challenge Service checks
  membership (403) and applies EF Core global query filters; Analytics keys start with the community.
- **Synchronous calls** use service names (`http://user-service:8080`: Docker DNS locally, ECS Service Connect on AWS)
  with Polly retry, circuit breaker and timeouts. `/internal/*` is never routed from outside.
- **Events** are delivered at least once, so every consumer is idempotent (processed-events table or conditional
  DynamoDB writes).
- Every service exposes `/health`, `/health/ready`, Swagger UI at `/swagger` and `/openapi/v1.json`, and answers with
  `{ success, message, data, errors }`.

Details: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Run locally (Docker Desktop only)

```powershell
git clone https://github.com/SatakshiAgnihotry/HabitLoop.git
cd HabitLoop
copy .env.example .env      # then edit .env: letters and digits only for POSTGRES_PASSWORD, JWT_SECRET ≥ 32 characters
docker compose up --build -d
docker compose run --rm seed     # demo data; log in as asha.demo@example.com with DEMO_PASSWORD from .env
```

`.env` holds `POSTGRES_PASSWORD`, `JWT_SECRET`, `WEBHOOK_SECRET` and `DEMO_PASSWORD`. With less than ~8 GB for Docker,
build the images one at a time first:
`foreach ($s in 'user-service','activity-service','challenge-service','integration-service','analytics-service','recommendation-service','event-router','nginx') { docker compose build $s }`

| URL | What |
|---|---|
| http://localhost:8080 | The website + `/api/*` (nginx: the local stand-in for CloudFront + ALB, same path rules) |
| http://localhost:5001/swagger … 5006/swagger | Swagger UI of User, Activity, Challenge, Integration, Analytics, Recommendation |
| http://localhost:5010/routes | Event router (local stand-in for EventBridge + SQS + Lambda): its routing table |

Compose runs `postgres` (17, with the 5 databases), `dynamodb-local`, the 6 services, the `event-router` and `nginx`
(the built site + routing). Data survives restarts; `docker compose down -v` removes it.

- **Demo data** ([tools/seed](tools/seed/README.md)): 4 users, 3 communities, 3 challenges and 4 weeks of history,
  shaped so every recommendation rule fires for the demo user Asha.
- **Command-line partner** ([tools/mock-wearable](tools/mock-wearable/README.md)):
  `docker compose run --rm mock-wearable -u <mw-id>` sends a signed webhook (`-a kayak` for a rejected one,
  `--times 2` for a duplicate, plus a bad signature and an old timestamp).

## API docs and Postman

- **OpenAPI:** [docs/api/](docs/api/) has one `*.openapi.json` per service (also served at `/openapi/v1.json` and
  `/swagger`).
- **Postman:** [postman/HabitLoop.postman_collection.json](postman/HabitLoop.postman_collection.json) has folders for
  the case-study steps (register → challenge → wearable → analytics → recommendations), tenant isolation (403/401) and
  extras (hand-signed webhook, bad signature, dismiss, archive). Run it in the Collection Runner or with Newman:

  ```powershell
  $secret = (Select-String -Path .env -Pattern '^WEBHOOK_SECRET=(.*)$').Matches[0].Groups[1].Value
  docker run --rm -v "${PWD}/postman:/etc/newman" postman/newman run HabitLoop.postman_collection.json --env-var baseUrl=http://host.docker.internal:8080 --env-var "webhookSecret=$secret"
  ```
  Against AWS use `baseUrl=https://dy4b62qmjjxaz.cloudfront.net`.

## Deployment on AWS

Follow [docs/AWS_DEPLOYMENT_GUIDE.md](docs/AWS_DEPLOYMENT_GUIDE.md) (region ap-south-1).

| Layer | Setup |
|---|---|
| Network | VPC `10.0.0.0/16`, 2 AZs × public / private-app / private-DB subnets, one NAT Gateway, S3 + DynamoDB gateway endpoints, a NACL per tier, security groups chained ALB → ECS → RDS |
| Edge | CloudFront (HTTPS on `*.cloudfront.net`): `/*` → private S3 bucket (OAC) with an SPA rewrite function, `/api/*` → ALB (no caching). The ALB accepts only the CloudFront origin-facing prefix list |
| Compute | ECS Fargate cluster `habitloop-cluster`, 6 services (0.25 vCPU / 1 GB), Service Connect `habitloop.local`, target-tracking auto scaling 1–3 tasks at 60 % CPU, images in ECR (scan on push) |
| Data | RDS PostgreSQL 18 `db.t4g.micro`, gp3 20 GiB, Single-AZ (private, encrypted, password managed by RDS in Secrets Manager); DynamoDB on-demand with TTL |
| Events | EventBridge `habitloop-bus` with 5 rules, 4 SQS queues + DLQs, Lambda `habitloop-partner-event-processor` (.NET 10) |
| Config | non-secret settings as task-definition environment variables (the ECS equivalent of ConfigMaps); secrets injected from Secrets Manager by ECS; no access keys (task roles) |
| Security | one task role per service with only what it needs (for example Analytics: its table and its queue) |
| Observability | JSON logs → CloudWatch Logs with a correlation ID, Container Insights, dashboard `habitloop-dashboard`, 8 alarms (latency, 5xx, login failures, queue depth, DLQ, running tasks, Lambda errors, failed events) → SNS email |

IAM policies, task definitions, EventBridge patterns, queue policies, the CloudFront function and the dashboard are
files in [docs/aws/](docs/aws/); the guide says where each one is pasted in the console.

## Repository layout

```
src/Shared/HabitLoop.Contracts     enums, events, JSON rules, partner webhook format + normalizer (also used by the Lambda)
src/Shared/HabitLoop.Shared        service building blocks: ApiResponse, errors, JWT, correlation ID, event buses, SQS consumer, tenancy
src/Services/*                     the 6 microservices (Controllers, Contracts, Domain, Data + Migrations, Services, Dockerfile)
src/Lambdas/PartnerEventProcessor  AWS Lambda: validates and normalizes partner events
src/Local/EventRouter              local only: stands in for EventBridge + SQS + the Lambda in Docker Compose
frontend/packages/habitloop-ui     Stencil Web Components
frontend/apps/web                  SvelteKit app (static build; nginx image via frontend/Dockerfile)
local/                             nginx config (local CloudFront + ALB), Postgres init script
docs/                              architecture, guides, diagram, contracts, OpenAPI, AWS templates (docs/aws), screenshots
postman/                           Postman collection
tools/seed, tools/mock-wearable    demo data and the command-line partner
```

## Deliverables

| Case study deliverable | Where |
|---|---|
| Source code with commits | This repository |
| Architecture in the README | [Architecture in short](#architecture-in-short) and [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| Local setup with Docker Compose | [Run locally](#run-locally-docker-desktop-only) |
| API documentation (OpenAPI / Postman) | [docs/api/](docs/api/), [postman/](postman/) |
| End-to-end walkthrough | [docs/WALKTHROUGH.md](docs/WALKTHROUGH.md) |
| Network architecture diagram | [docs/network-architecture.png](docs/network-architecture.png) (source: [.drawio](docs/network-architecture.drawio)) |
| AWS deployment screenshots | [docs/screenshots/](docs/screenshots/README.md) |
| Demo recording | https://nagarro-my.sharepoint.com/:v:/p/satakshi_agnihotri/IQANYvAICHozQ5Dzb0QthnAIAY7-vgvBNjU5jo--63z1Mww?nav=eyJyZWZlcnJhbEluZm8iOnsicmVmZXJyYWxBcHAiOiJTdHJlYW1XZWJBcHAiLCJyZWZlcnJhbFZpZXciOiJTaGFyZURpYWxvZy1MaW5rIiwicmVmZXJyYWxBcHBQbGF0Zm9ybSI6IldlYiIsInJlZmVycmFsTW9kZSI6InZpZXcifX0%3D&e=QGHg8i |
