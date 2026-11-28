# HabitLoop on AWS: step-by-step console guide

Region **ap-south-1 (Mumbai)** everywhere. Resource names start with `habitloop-`, all lower case (S3 and ECR allow nothing else). Two exceptions you already created: SNS topic `Habitloop-alerts` and budget `Habitloop-budget`.
Everything is done in the **AWS console**. Only three things need the laptop, because they need Docker: building and
pushing the service images (step 3), the Lambda package (step 8) and the website files (step 14).

Every step ends with a **✅ Check**. Don't go on until it passes. If something fails, check the error (or the
CloudWatch log lines) against the **Troubleshooting** table at the end: it lists the usual problems.
📸 marks a screenshot for the submission. The full list is in the **Screenshot checklist** at the end. They are saved by AWS service in
`docs/screenshots/<service>/` (see its README).

```
Browser ──HTTPS──► CloudFront ──/*──────► S3 habitloop-frontend-<n>   (Origin Access Control, bucket stays private)
                       └──────/api/*───► ALB habitloop-alb (public subnets, port 80, CloudFront IPs only)
                                           └─► ECS Fargate, 6 services (private app subnets, Service Connect habitloop.local)
                                                 ├─► RDS PostgreSQL habitloop-postgres (private DB subnets)
                                                 ├─► DynamoDB habitloop-analytics (gateway endpoint)
                                                 └─► EventBridge habitloop-bus ─► Lambda habitloop-partner-event-processor
                                                                        └─► SQS habitloop-*-queue (+DLQs) ─► services
```

## Time and cost

| Part | Steps | Your time (roughly) |
|---|---|---|
| Account, network, ECR push (runs in the background), RDS | 0–4 | 1.5 h |
| Secrets, DynamoDB, SQS, Lambda, EventBridge, IAM, logs | 5–10 | 1.5 h |
| ALB, ECS services, S3 + CloudFront, first test | 11–14 | 1.5 h |
| Monitoring, demo checks, screenshots | 15–17 | 1 h |

**Cost while everything runs: about $5–6 per day** (NAT Gateway ~$1.4, 6 Fargate tasks ~$2.4, ALB ~$0.6,
RDS db.t4g.micro ~$0.5, public IPv4 addresses ~$0.4, the rest is cents). Your credits cover this. Tear down after
you submit (last section). Nothing here needs a custom domain or a certificate.

## Before you start (laptop)

1. Docker Desktop is running, and the AWS CLI on the laptop is signed in to this account (the ECR push commands in
   step 3 use it to log Docker in).
2. Check the CPU type your images are built for:
   `docker run --rm alpine uname -m`. **x86_64** → nothing to do. **aarch64** (an ARM laptop) → in every file in
   `docs/aws/task-definitions/` change `"X86_64"` to `"ARM64"` before step 12.
3. Open Notepad and keep these values as you create them (you'll paste them later):

| Value | Where you get it |
|---|---|
| Account ID | top-right menu in the console |
| ALB DNS name | step 11 |
| Bucket name `habitloop-frontend-<n>` | step 14 |
| CloudFront domain `dxxxx.cloudfront.net` and distribution ID | step 14 |
| `WEBHOOK_SECRET` and `DEMO_PASSWORD` | your `.env` |

**Filling the templates.** The JSON files in `docs/aws/` (IAM policies, queue policies, task definitions, the
dashboard, one EventBridge pattern) contain placeholders. Before you paste one into the console, open it in an editor
(Notepad: Ctrl+H, Replace all) and replace each placeholder with its value:

| Placeholder | Value | Where you find it in the console |
|---|---|---|
| `{{ACCOUNT_ID}}` | 12 digits | top-right account menu |
| `{{REGION}}` | `ap-south-1` | – |
| `{{IMAGE_TAG}}` | `v1` | the tag you pushed in step 3 |
| `{{DB_HOST}}` | `habitloop-postgres.xxxx.ap-south-1.rds.amazonaws.com` | RDS → `habitloop-postgres` → Connectivity & security → **Endpoint** (step 4) |
| `{{DB_SECRET_ARN}}` | `arn:aws:secretsmanager:…:secret:rds!db-…` | RDS → `habitloop-postgres` → Configuration → **Master credentials ARN** (step 4) |
| `{{JWT_SECRET_ARN}}`, `{{WEBHOOK_SECRET_ARN}}` | `arn:aws:secretsmanager:…:secret:habitloop/…` | Secrets Manager → the secret → **Secret ARN** (step 5) |
| `{{ALB_ARN_SUFFIX}}` | `app/habitloop-alb/<id>` | EC2 → Load balancers → `habitloop-alb` → ARN: the part after `loadbalancer/` (step 11) |

Keep the filled copies in a folder outside the repo, so no account details end up in git. If a pasted file still
shows `{{`, a value is missing.

---

## Step 0. Account: plan, budget, alert email (15 min)

**0.1 Plan.** Your account is on the **Free plan**. AWS says the Free plan blocks "a subset of services", but it
doesn't publish a clear list for ECS, Fargate or NAT Gateway. Your account also has the
`BudgetsSpendLimitDenyNewWorkloads` policy, which can block new RDS, ECS, NAT, SQS, Lambda and CloudFront resources
when the *forecast* nears the spend limit. With 2 days left, don't risk it:
**Billing and Cost Management → (Free Tier / Plan) → Upgrade plan → Paid plan.** Your **remaining credits still
apply** to the bills. You only pay once the credits run out, and this deployment uses about $25 of the $140.
If you decide to stay on the Free plan, at least check the **spend limit** on the same page and raise it above $60.

**0.2 Budget alarm.** Billing → **Budgets** → Create budget → *Use a template* → **Monthly cost budget**.
Name `Habitloop-budget`, amount **$10**, email = yours → Create. (It warns at 85% and 100% of actual and forecast spend.)

**0.3 Alert topic** (the alarms in step 15 email you through it). **SNS** → Topics → Create topic → **Standard**,
name `Habitloop-alerts` → Create. Then *Create subscription* → protocol **Email**, endpoint = your email → Create.
Open the email from AWS and click **Confirm subscription**.

✅ Check: SNS → Subscriptions shows the email as **Confirmed**.

---

## Step 1. Network: VPC, subnets, NAT, endpoints (25 min)

3 tiers in 2 AZs.

| Tier | Subnets (AZ a / AZ b) | Holds | Internet |
|---|---|---|---|
| Public | `habitloop-public-1` 10.0.0.0/24, `habitloop-public-2` 10.0.1.0/24 | ALB, NAT Gateway | via Internet Gateway |
| Private app | `habitloop-private-app-1` 10.0.10.0/24, `habitloop-private-app-2` 10.0.11.0/24 | ECS tasks | out only, via NAT |
| Private DB | `habitloop-private-db-1` 10.0.20.0/24, `habitloop-private-db-2` 10.0.21.0/24 | RDS | none (local only) |

**1.1 Create it with the wizard.** VPC console → **Create VPC** → **VPC and more**:
- Name tag auto-generation: **on**, `habitloop`. IPv4 CIDR `10.0.0.0/16`. No IPv6. Tenancy Default.
- Number of AZs **2** (Customize AZs: ap-south-1a, ap-south-1b).
- Public subnets **2**. Private subnets **4**.
- **Customize subnets CIDR blocks**: public `10.0.0.0/24`, `10.0.1.0/24`; private `10.0.10.0/24`, `10.0.11.0/24`,
  `10.0.20.0/24`, `10.0.21.0/24` (in the order the wizard lists them; check the AZ shown next to each box: the
  first two private ones must be one in each AZ, and so must the last two).
- NAT gateways: **In 1 AZ**. VPC endpoints: **S3 Gateway**. DNS hostnames and DNS resolution: **both on**.
- **Create VPC**. 📸 the preview diagram before you click, or the result page.

**1.2 Rename** (Subnets list → click the name to edit it): the wizard's names → the names in the table above
(10.0.10.x/10.0.11.x = app, 10.0.20.x/10.0.21.x = DB). Rename the VPC `habitloop-vpc`.
**Route tables: one per tier (3).** The wizard makes one per private subnet (4), because it assumes one NAT per AZ.
With a single NAT, the two app tables are identical, and so are the two DB tables, so keep one of each:
- Rename the public one `habitloop-rt-public`, `…rtb-private1…` → `habitloop-rt-private-app`,
  `…rtb-private3…` → `habitloop-rt-private-db`.
- `habitloop-rt-private-app` → **Subnet associations → Edit** → tick both app subnets (10.0.10.0/24, 10.0.11.0/24) → Save.
  `habitloop-rt-private-db` → the same with both DB subnets (10.0.20.0/24, 10.0.21.0/24).
- Endpoints → the S3 endpoint → Actions → **Manage route tables** → keep only `habitloop-rt-private-app` and
  `habitloop-rt-private-db` → Save.
- Delete the two leftover private route tables (`…rtb-private2…`, `…rtb-private4…`; they now have 0 subnets).
- Leave the unnamed **main** route table alone.

**1.3 DB subnets get no internet.** Route tables → `habitloop-rt-private-db` → Routes → **Edit routes** → **Remove** the
`0.0.0.0/0 → nat-…` route → Save. Only the `local` route and the S3 endpoint prefix list (`pl-…`) stay.

**1.4 DynamoDB gateway endpoint** (free, keeps Analytics → DynamoDB traffic inside AWS).
Endpoints → Create endpoint → name `habitloop-dynamodb-endpoint`, type **AWS services**, search `dynamodb`, pick
`com.amazonaws.ap-south-1.dynamodb` (**Gateway**), VPC `habitloop-vpc`, route table **habitloop-rt-private-app** → Create.
Rename the wizard's S3 endpoint `habitloop-s3-endpoint`.

✅ Check: the VPC's **Resource map** shows 6 subnets, the NAT Gateway in a public subnet, 3 named route tables
(+ the main one): public → IGW, app → NAT + S3, DB → local + S3 only (no NAT). 📸 resource map.

---

## Step 2. Security groups and NACLs (20 min)

**2.1 Security groups** (VPC → Security groups → Create, VPC `habitloop-vpc`). Keep the default outbound rule (all).

| Name | Inbound rule | Why |
|---|---|---|
| `habitloop-alb-sg` | HTTP **80**, source **Prefix list** `com.amazonaws.global.cloudfront.origin-facing` | Only CloudFront can reach the ALB |
| `habitloop-ecs-sg` | Custom TCP **8080** from `habitloop-alb-sg`; Custom TCP **8080** from `habitloop-ecs-sg` (add this rule after creating the group: edit inbound rules, source = the group itself) | ALB → services, and service → service (Service Connect) |
| `habitloop-rds-sg` | PostgreSQL **5432** from `habitloop-ecs-sg` | Only the services reach the database |

**2.2 Network ACLs** (VPC → Network ACLs → Create, VPC `habitloop-vpc`, then *Edit inbound/outbound rules* and
*Edit subnet associations*). NACLs are **stateless**, so replies need the "ephemeral ports" 1024–65535.
New NACLs deny everything until you add the rules.

`habitloop-nacl-public`, associated with `habitloop-public-1`, `habitloop-public-2`:

| Dir | # | Type | Port | Source / destination | Allow |
|---|---|---|---|---|---|
| In | 100 | HTTP | 80 | 0.0.0.0/0 | ✔ (CloudFront → ALB; the security group narrows it to CloudFront) |
| In | 110 | All traffic | all | 10.0.0.0/16 | ✔ (app subnets → NAT, replies from tasks to the ALB) |
| In | 120 | Custom TCP | 1024-65535 | 0.0.0.0/0 | ✔ (replies from the internet to the NAT Gateway) |
| Out | 100 | All traffic | all | 0.0.0.0/0 | ✔ |

`habitloop-nacl-app`, associated with `habitloop-private-app-1`, `habitloop-private-app-2`:

| Dir | # | Type | Port | Source / destination | Allow |
|---|---|---|---|---|---|
| In | 100 | Custom TCP | 8080 | 10.0.0.0/16 | ✔ (ALB and other services) |
| In | 110 | Custom TCP | 1024-65535 | 0.0.0.0/0 | ✔ (replies: AWS APIs and ECR via NAT, RDS) |
| Out | 100 | All traffic | all | 0.0.0.0/0 | ✔ |

`habitloop-nacl-db`, associated with `habitloop-private-db-1`, `habitloop-private-db-2`:

| Dir | # | Type | Port | Source / destination | Allow |
|---|---|---|---|---|---|
| In | 100 | PostgreSQL | 5432 | 10.0.10.0/24 | ✔ |
| In | 110 | PostgreSQL | 5432 | 10.0.11.0/24 | ✔ |
| Out | 100 | Custom TCP | 1024-65535 | 10.0.10.0/24 | ✔ |
| Out | 110 | Custom TCP | 1024-65535 | 10.0.11.0/24 | ✔ |

(DNS lookups to the VPC's own resolver are never blocked by NACLs, so no DNS rule is needed.)

✅ Check: each subnet's **Network ACL** tab shows its `habitloop-nacl-*`. 📸 the three security groups' inbound rules and
one NACL's rules.

---

## Step 3. ECR and the image push (15 min of clicking, then it uploads in the background)

**3.1 Scan on push.** ECR → Private registry → **Settings → Scanning** (Features & settings) → **Basic scanning**,
add a filter `*` with **Scan on push** → Save.

**3.2 Six repositories.** ECR → Create repository (private): `habitloop/user-service`, `habitloop/activity-service`,
`habitloop/challenge-service`, `habitloop/integration-service`, `habitloop/analytics-service`, `habitloop/recommendation-service`.
Tag mutability Mutable, encryption AES-256.

**3.3 Build and push.** Images can only be built where Docker runs (the laptop). In a terminal in the repo folder:
1. Set the environment variable `BUILDX_NO_DEFAULT_ATTESTATIONS=1` (one plain image per tag, so ECR can scan it by tag).
2. `docker compose build user-service activity-service challenge-service integration-service analytics-service recommendation-service`
   (builds `habitloop/<service>:local`; one at a time if the laptop runs out of memory).
   Also build the two laptop tools used in step 14: `docker compose --profile tools build seed mock-wearable`.
3. ECR → `habitloop/user-service` → **View push commands**. Run its **login** command once (it is valid for 12 hours),
   then its **tag** and **push** commands, with `habitloop/user-service:local` as the source image and the tag **v1**.
4. The same tag + push for the other five repositories. The images share their base layers, so later pushes are
   quicker. A stalled push: stop it and push again (finished layers are skipped).

Go on with step 4 while the pushes run.

✅ Check: each repository has tag **v1**, and the scan shows no Critical findings.
📸 the repository list and one image's scan result.

---

## Step 4. RDS PostgreSQL (10 min, then ~15 min of waiting)

**4.1 Subnet group.** RDS → Subnet groups → Create: name `habitloop-db-subnet-group`, VPC `habitloop-vpc`, AZs a and b, subnets
**10.0.20.0/24 and 10.0.21.0/24** (the DB subnets only).

**4.2 Database.** RDS → Create database → **Standard create**:
- Engine **PostgreSQL**, version **18.x** (the default; must be 15 or newer because of `NULLS NOT DISTINCT`).
- Templates **Free tier** (or Dev/Test with the options below). Availability **Single-AZ** (cost choice).
- DB instance identifier **`habitloop-postgres`** (the scripts look for this name). Master username **`habitloop`**.
- Credentials management: **Managed in AWS Secrets Manager** (encryption key `aws/secretsmanager`).
- Instance **db.t4g.micro**. Storage **gp3, 20 GiB**, storage autoscaling **off**.
- Connectivity: don't connect to an EC2 compute resource. VPC `habitloop-vpc`, subnet group `habitloop-db-subnet-group`,
  **Public access: No**, security group: remove `default`, choose **`habitloop-rds-sg`**. AZ: no preference.
- Database authentication: password. Monitoring: Performance Insights **off**, Enhanced monitoring **off**.
- Additional configuration: **Initial database name: leave empty** (each service creates its own database on its
  first start: `users_db`, `activity_db`, `challenge_db`, `integration_db`, `recommendation_db`).
  Backup retention **1 day**. Encryption **on** (default key). **Deletion protection off** (for the teardown).
- Create database.

While it's being created, go on with step 5. You can skip "View connection details" (the password lives in the secret).

✅ Check: status **Available**; Configuration tab → **Master credentials ARN** shows a secret `rds!db-…`.
📸 the Connectivity & security tab (no public access, the subnet group, `habitloop-rds-sg`).

---

## Step 5. Secrets Manager (5 min)

Secrets Manager → Store a new secret → **Other type of secret** → **Plaintext** tab → delete the `{}` and paste the
value → key `aws/secretsmanager` → Next → name → Next → no rotation → Store.

| Secret name | Value |
|---|---|
| `habitloop/jwt-key` | a **new** random key of 64 characters or more (not your local one). For example open **CloudShell** (bottom left of the console) and run `openssl rand -base64 48` |
| `habitloop/webhook-secret` | the `WEBHOOK_SECRET` from your `.env` (so the command-line Mock Wearable on the laptop can sign for AWS too) |

The third secret (the database password) was made by RDS in step 4. No secret is ever written into a file, an image
or a task definition: ECS reads them when a task starts (step 13).

✅ Check: three secrets: `habitloop/jwt-key`, `habitloop/webhook-secret`, `rds!db-…`. 📸 the list.

---

## Step 6. DynamoDB (5 min)

DynamoDB → Tables → Create table: name **`habitloop-analytics`**, partition key **`pk`** (String), sort key **`sk`**
(String). Table settings **Customize** → capacity mode **On-demand**. No secondary indexes. Encryption: owned by
DynamoDB. Create.
Then open the table → **Additional settings → Time to Live (TTL) → Turn on** → attribute name **`ttl`** → Turn on.
(The `ttl` attribute removes the 7-day duplicate-check markers by itself, docs/contracts/database.md.)

✅ Check: table **Active**, capacity **On-demand**, TTL **On (ttl)**. 📸 the Overview tab.

---

## Step 7. SQS queues (15 min)

First the **5 dead-letter queues**, then the **4 queues** (each points to its DLQ).
SQS → Create queue → **Standard**.

| Name | Settings |
|---|---|
| `habitloop-activity-queue-dlq`, `habitloop-integration-queue-dlq`, `habitloop-analytics-queue-dlq`, `habitloop-recommendation-queue-dlq`, `habitloop-partner-events-dlq` | Message retention **14 days**. Everything else default. |
| `habitloop-activity-queue`, `habitloop-integration-queue`, `habitloop-analytics-queue`, `habitloop-recommendation-queue` | Visibility timeout **60 s**, receive message wait time **20 s** (long polling, fewer requests), retention 4 days. Encryption: **SSE-SQS** (the default; EventBridge can't send to a queue that uses the `aws/sqs` KMS key). **Dead-letter queue: Enabled** → its `-dlq`, **Maximum receives 5**. |

**Access policy** (who may send): for each of the 4 queues and `habitloop-partner-events-dlq`: open the queue →
**Edit** → Access policy → **Advanced** → paste the matching file from `docs\aws\sqs\` (for example
`habitloop-activity-queue-policy.json`) with `{{ACCOUNT_ID}}` and `{{REGION}}` filled in (see **Filling the
templates** above) → Save. It lets **only EventBridge rules on habitloop-bus** send messages.

✅ Check: 9 queues; each main queue shows its DLQ under **Dead-letter queue**. 📸 the queue list and one queue's
Dead-letter queue + Access policy tabs.

---

## Step 8. Lambda: Partner Event Processor (10 min)

**8.1 Package** (laptop, Docker only). In the repo folder:
`docker run --rm -v "<repo folder>:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 dotnet publish src/Lambdas/PartnerEventProcessor/PartnerEventProcessor.csproj -c Release -o /src/artifacts/lambda/publish`.
Then open `artifacts\lambda\publish`, select **all files inside it** → right-click → **Compress to ZIP file** →
name it `habitloop-partner-event-processor.zip` (~600 KB). The files must be at the top of the zip, not in a folder.

**8.1b Role first.** IAM → Roles → Create role → AWS service → **Lambda** → managed policy
**AWSLambdaBasicExecutionRole** → name **`habitloop-lambda-partner-processor-role`** → Create. (Making it yourself keeps
it least privilege. On some accounts the "basic permissions" option in the Lambda wizard hands out a broad
`PowerUserRole` instead; don't use that one.)

**8.2 Create.** Lambda → Create function → **Author from scratch**: name **`habitloop-partner-event-processor`**, runtime
**.NET 10 (C#/F#/PowerShell)** (`dotnet10`), architecture **x86_64**, execution role **Use an existing role** →
`habitloop-lambda-partner-processor-role` → Create. Not in a VPC (it only talks to EventBridge).
- Code → **Upload from → .zip file** → the zip → Save.
- Code → Runtime settings → **Edit** → Handler:
  `HabitLoop.PartnerEventProcessor::HabitLoop.PartnerEventProcessor.Function::HandleAsync` → Save.
- Configuration → General → Edit: memory **256 MB**, timeout **15 s**.
- Configuration → Environment variables → `EVENT_BUS_NAME` = `habitloop-bus`.
- Configuration → Permissions → click the role name (opens IAM) → **Add permissions → Create inline policy → JSON** →
  paste `docs\aws\iam\lambda-partner-processor.json` (filled in) → name `habitloop-lambda-put-events` → Create.

✅ Check: Runtime settings show `dotnet10` and the handler above; the role has exactly **AWSLambdaBasicExecutionRole**
+ the inline `habitloop-lambda-put-events`. 📸 the function overview + configuration + the role's permissions.

---

## Step 9. EventBridge: bus and rules (15 min)

**9.1 Bus.** EventBridge → Event buses → set the type filter to **Classic** → Create: name **`habitloop-bus`** (no
archive, no schema discovery). It must be a **classic** bus (ARN `…:event-bus/habitloop-bus`). The newer "Custom event
buses" type (ARN `…:event-busv2/habitloop-bus/<id>`) works with subscriptions, not rules, and doesn't match the IAM and
SQS policies.

**9.2 Rules** on `habitloop-bus` (Rules → select event bus **habitloop-bus** → Create rule → *Rule with an event pattern* →
Event source **Other** → Creation method **Custom pattern (JSON editor)** → paste the file from
`docs\aws\eventbridge\` → target(s) → Next → Create).
On the target page, **untick "Use execution role"**: otherwise the console attaches a broad
`EventBridge-Rules-PowerUser-…` role. Without it EventBridge uses the Lambda's resource policy (the console adds it)
and the queues' access policies from step 7. Check the target **type** of every rule: rules 2–5 must point to their
**SQS queue**, not to the Lambda.

| Rule | Pattern file | Target(s) |
|---|---|---|
| `habitloop-rule-partner-received` | `habitloop-rule-partner-received.json` | **Lambda** `habitloop-partner-event-processor`. Additional settings: retry policy **max age 1 h, 3 retries**; dead-letter queue **`habitloop-partner-events-dlq`** |
| `habitloop-rule-to-activity` | `habitloop-rule-to-activity.json` | **SQS** `habitloop-activity-queue` |
| `habitloop-rule-to-integration` | `habitloop-rule-to-integration.json` | **SQS** `habitloop-integration-queue` |
| `habitloop-rule-to-analytics` | `habitloop-rule-to-analytics.json` | **SQS** `habitloop-analytics-queue` |
| `habitloop-rule-to-recommendation` | `habitloop-rule-to-recommendation.json` | **SQS** `habitloop-recommendation-queue` |

Each rule is "one consumer" and matches on `detail-type` (docs/contracts/events.md §2). Together they give exactly
the routing table in events.md: for example `activity.logged` goes to Analytics **and** Recommendation, and
`partner.event.normalized` to Activity **and** Integration.

✅ Check: 5 rules on `habitloop-bus`, all Enabled. The Lambda shows **EventBridge (CloudWatch Events)** as a trigger.
Open each rule → **Targets** tab: `habitloop-rule-partner-received` shows the Lambda, the other four their queue,
and no role is listed.
📸 the rule list and the partner-received rule's targets.

---

## Step 10. IAM roles for ECS (15 min)

RDS and the secrets exist now, so every value for **Filling the templates** except the ALB is known. Everything below
pastes from `docs\aws\iam\` (filled in).

**10.1 Task execution role** (ECS uses it to pull images, write logs and read the secrets at start-up).
IAM → Roles → Create role → AWS service → **Elastic Container Service → Elastic Container Service Task** → add the
managed policy **AmazonECSTaskExecutionRolePolicy** → name **`habitloop-ecs-task-execution-role`** → Create.
Open it → Add permissions → Create inline policy → JSON → `ecs-task-execution-secrets.json` → name
`habitloop-read-secrets` → Create. (It can read exactly the 3 HabitLoop secrets, nothing else.)

**10.2 Task roles** (what the **code** may do; one per service, least privilege). Same use case
(*Elastic Container Service Task*), **no managed policy**, then an inline policy from the file:

| Role | Inline policy file | Allows |
|---|---|---|
| `habitloop-activity-task-role` | `task-activity.json` | PutEvents on `habitloop-bus`; receive/delete on `habitloop-activity-queue` |
| `habitloop-challenge-task-role` | `task-challenge.json` | PutEvents on `habitloop-bus` |
| `habitloop-integration-task-role` | `task-integration.json` | PutEvents on `habitloop-bus`; `habitloop-integration-queue` |
| `habitloop-analytics-task-role` | `task-analytics.json` | Get/Put/Query/DescribeTable on `habitloop-analytics`; `habitloop-analytics-queue` |
| `habitloop-recommendation-task-role` | `task-recommendation.json` | PutEvents on `habitloop-bus`; `habitloop-recommendation-queue` |

The User Service calls no AWS API, so it has **no task role**. The policy files in `docs/aws/iam/` are the same as
what you paste.

✅ Check: 6 `habitloop-*` roles. 📸 the analytics role's inline policy (a good least-privilege example).

---

## Step 11. Log groups, target groups and the ALB (20 min)

**11.1 Log groups.** CloudWatch → Log groups → Create, retention **1 week**:
`/ecs/habitloop-user-service`, `/ecs/habitloop-activity-service`, `/ecs/habitloop-challenge-service`, `/ecs/habitloop-integration-service`,
`/ecs/habitloop-analytics-service`, `/ecs/habitloop-recommendation-service`.

**11.2 Six target groups.** EC2 → Target groups → Create: target type **IP addresses**, name below, protocol
**HTTP**, port **8080**, VPC `habitloop-vpc`, protocol version HTTP1. Health check path **`/health`**; Advanced: healthy
threshold **2**, unhealthy **3**, timeout **5 s**, interval **15 s**, success codes **200**. Next → **don't register
any targets** (ECS does that) → Create. Then Attributes → Edit → **Deregistration delay 30 s** (quicker deploys).

`habitloop-tg-user`, `habitloop-tg-activity`, `habitloop-tg-challenge`, `habitloop-tg-integration`, `habitloop-tg-analytics`, `habitloop-tg-recommendation`

**11.3 Load balancer.** EC2 → Load balancers → Create → **Application Load Balancer**: name **`habitloop-alb`**,
**Internet-facing**, IPv4, VPC `habitloop-vpc`, AZs a + b with **habitloop-public-1 / habitloop-public-2**, security group: remove
`default`, add **`habitloop-alb-sg`**. Listener **HTTP : 80**, default action forward to `habitloop-tg-user` (changed in 11.4).
Create. Copy the **DNS name** into your notes.

**11.4 Routing rules**. Listeners → HTTP:80 → first **edit the default
action**: **Return fixed response**, code **404**, content type `application/json`, body
`{"success":false,"message":"Unknown API route.","data":null,"errors":null}`.
Then **Add rule** for each row (condition **Path**; one rule may hold up to 5 paths, so Challenge has two rules):

| Priority | Paths | Forward to |
|---|---|---|
| 10 | `/api/auth/*`, `/api/users/*` | `habitloop-tg-user` |
| 20 | `/api/habits`, `/api/habits/*`, `/api/activity/*` | `habitloop-tg-activity` |
| 30 | `/api/communities`, `/api/communities/*`, `/api/challenges`, `/api/challenges/*` | `habitloop-tg-challenge` |
| 31 | `/api/invites`, `/api/invites/*` | `habitloop-tg-challenge` |
| 40 | `/api/integrations`, `/api/integrations/*`, `/api/webhooks/*` | `habitloop-tg-integration` |
| 50 | `/api/analytics/*` | `habitloop-tg-analytics` |
| 60 | `/api/recommendations`, `/api/recommendations/*` | `habitloop-tg-recommendation` |

`/internal/*`, `/swagger` and `/health` are **not** routed, so they get the 404: only HabitLoop tasks can call
`/internal/*` (conventions.md §8).

✅ Check: 7 rules + the default. Opening `http://<alb-dns>/api/auth/login` from your laptop **times out**: correct,
only CloudFront may reach the ALB. 📸 the listener rules.

---

## Step 12. ECS cluster and task definitions (15 min)

**12.1 Cluster.** ECS → Clusters → Create: name **`habitloop-cluster`**, infrastructure **AWS Fargate (serverless)** only.
**Service Connect defaults → default namespace `habitloop.local`** (it creates a Cloud Map namespace). Monitoring:
**Container Insights** on (the standard one, not "with enhanced observability"). Create.

**12.2 Task definitions.** Fill `{{ACCOUNT_ID}}`, `{{REGION}}`, `{{IMAGE_TAG}}`, `{{DB_HOST}}` and the 3 secret ARNs in
the 6 files in `docs\aws\task-definitions\` (not every file has every placeholder). Then 6 times:
ECS → Task definitions → **Create new task definition with JSON** → delete the sample → paste
the filled `habitloop-<service>-service.json` → Create.

What's in them (so you can explain it in the demo): Fargate, **0.25 vCPU / 1 GB**, port **8080** named `http`,
`awslogs` to `/ecs/habitloop-<service>`; **environment** = the non-secret config (the ECS version of the case study's
"ConfigMaps"); **secrets** = `Jwt__Key`, the webhook secret, and `Database__Username` / `Database__Password`
taken straight from the RDS-managed secret's `username` / `password` fields. The services build their connection
string from `Database__Host` + `Database__Name` + those two (`DatabaseConnection.cs`, SSL required).

✅ Check: 6 task definitions `habitloop-<service>-service:1`. 📸 one task definition's JSON or container details with the
Secrets section (it shows ARNs only, never the values).

---

## Step 13. ECS services (30 min, mostly waiting)

Create them in this order: **user, challenge, activity, integration, analytics, recommendation** (later ones call
earlier ones). For each: ECS → `habitloop-cluster` → Services → **Create**:

- Compute: **Launch type FARGATE**, platform LATEST.
- Deployment configuration: Service, task definition family `habitloop-<service>-service`, revision latest,
  service name **`habitloop-<service>-service`** (for example `habitloop-user-service`), desired tasks **1**.
  Deployment: rolling update, min 100 % / max 200 %, **deployment circuit breaker on with rollback**.
- **Networking**: VPC `habitloop-vpc`, subnets **habitloop-private-app-1, habitloop-private-app-2 only** (remove the others), security
  group **`habitloop-ecs-sg`** only, **Public IP off**.
- **Service Connect**: turn on → **Client and server** → namespace `habitloop.local` → Add port mappings and applications:
  port alias `http`, **discovery name = `<service>`** and **DNS = `<service>`**, port **8080**
  (for example `user-service` / `user-service` / 8080). This is what makes `http://user-service:8080` work on AWS
  exactly like in Docker Compose.
- **Load balancing**: Application Load Balancer → **use an existing load balancer** `habitloop-alb` → container
  `<service> 8080:8080` → **use an existing listener 80:HTTP** → **use an existing target group** `habitloop-tg-<name>` →
  health check grace period **120 s** (the first start also runs the database migrations).
- **Service auto scaling**: use auto scaling, **min 1, max 3**, policy **Target tracking**, name `habitloop-cpu-60`,
  metric **ECSServiceAverageCPUUtilization**, target **60**, scale-out cooldown **60 s**, scale-in cooldown
  **300 s**.
- Create.

A new service takes 2–4 minutes: the task pulls its image through the NAT Gateway, reads its secrets, migrates its
database and must pass 2 health checks.

✅ Check: each service shows **1/1 tasks running** and its target group shows 1 **healthy** target.
The log group `/ecs/habitloop-user-service` has a line `Database migrations applied for UsersDbContext`; the consumers'
logs have `SqsConsumerStarted`. 📸 the cluster's services list, one service's Service Connect panel, and one
target group with a healthy target.

---

## Step 14. S3 + CloudFront, then the first real test (35 min)

**14.1 Bucket.** S3 → Create bucket: general purpose, name **`habitloop-frontend-<some digits>`** (must be unique in all
of AWS), region ap-south-1, ACLs disabled, **Block all public access: on**, versioning off, SSE-S3. Create.

**14.2 Build and upload the site.**
1. Build the static files on the laptop (Docker only), in the repo folder:
   `docker build -f frontend/Dockerfile --target site --output type=local,dest=frontend-dist .`
   (The site needs no AWS settings: it calls `/api/*` on its own address, and CloudFront sends that to the ALB.)
2. S3 → your bucket → **Upload** → drag in **everything inside** `frontend-dist` (the files and the `_app` folder, not
   the `frontend-dist` folder itself) → **Upload**. The console sets each file's content type from its extension
   (a `.js` file must be `text/javascript`, otherwise the browser refuses it).
3. So browsers always get the newest page: select `index.html` and `_app/version.json` → **Actions → Edit metadata** →
   add **System defined → Cache-Control** = `no-cache` → Save. (The files under `_app/immutable/` have a hash in their
   name, so they can be cached.)

**14.3 SPA function.** CloudFront → **Functions** → Create function: name **`habitloop-spa-rewrite`**, runtime
**cloudfront-js-2.0** → paste `docs\aws\cloudfront\habitloop-spa-rewrite.js` → Save → **Publish** tab → Publish.
It sends `/dashboard`, `/challenges/<id>` and so on to `/index.html`. It is attached to the S3 behaviour only, so
API 403/404 answers are never replaced by the web page. (A distribution-wide "custom error page" would do that.)

**14.4 Distribution.** CloudFront → Create distribution. If you're asked to choose a pricing plan, choose
**pay-as-you-go** (the always-free monthly allowance covers this demo).
- Origin: **Amazon S3**, your bucket. Origin access: **Origin access control settings (recommended)** → create a
  new OAC (sign requests) → keep defaults.
- Default behaviour: viewer protocol **Redirect HTTP to HTTPS**, allowed methods **GET, HEAD**, cache policy
  **CachingOptimized**, **Function associations → Viewer request → CloudFront Functions → `habitloop-spa-rewrite`**.
- Web Application Firewall: **Do not enable security protections** (extra cost).
- Settings: price class **North America, Europe, Asia, Middle East and Africa** (includes India), IPv6 on,
  **Default root object `index.html`**, description `HabitLoop`. Create.
- The yellow banner says the S3 bucket policy must be updated → **Copy policy** → S3 → your bucket → Permissions →
  Bucket policy → Edit → paste → Save. (CloudFront, and only this distribution, can now read the bucket.)

**14.5 The API origin and behaviour.** Open the distribution:
- Origins → **Create origin**: origin domain = the **ALB DNS name**, protocol **HTTP only**, port 80, name
  `habitloop-alb-origin`, response timeout 30 s. Create.
- Behaviors → **Create behavior**: path pattern **`/api/*`**, origin `habitloop-alb-origin`, viewer protocol **Redirect
  HTTP to HTTPS**, allowed methods **GET, HEAD, OPTIONS, PUT, POST, PATCH, DELETE**, cache policy
  **CachingDisabled**, origin request policy **AllViewer** (forwards the `Authorization`, `X-Community-Id`,
  `X-Correlation-Id` and webhook signature headers, and query strings). No function. Create.
  Check under Behaviors that `/api/*` has precedence **0** and Default (`*`) is last.
- Copy the **distribution domain name** and **ID** into your notes. Wait until "Last modified" shows a date
  (deployed, ~5 minutes).

**14.6 First test.** Open `https://<dxxxx>.cloudfront.net`: the HabitLoop login page. Create an account, then
walk through onboarding (private community → habit "Morning Run" 3 km → connect the Mock Wearable).

**14.7 Demo data and API checks.**
1. **Demo data** (laptop, Docker): `docker run --rm -e HABITLOOP_URL=https://<dxxxx>.cloudfront.net -e DEMO_PASSWORD=<DEMO_PASSWORD from .env> habitloop/seed:local`
   → it ends with "Done: … API calls" (Asha, Ravi, Kiran, Meera and their 4 weeks of history).
2. **API checks** (Postman app): **Import** `postman/HabitLoop.postman_collection.json` → the collection →
   **Variables**: `baseUrl` = `https://<dxxxx>.cloudfront.net`, `webhookSecret` = the `WEBHOOK_SECRET` from `.env` →
   Save → **Run** (Collection Runner) → Run HabitLoop. Expected: every test passes (it creates its own users; a few
   requests wait for events, that's normal).

✅ Check: the 8 case-study steps on AWS:
1. Register + habit (website). 2. Join a challenge + connect the Mock Wearable.
3. Wearable page → **Simulate** 3.1 mi → the event turns **Processed** within a few seconds
   (Integration → EventBridge → **Lambda** → EventBridge → SQS → Activity and Integration).
4. Lambda → Monitor → logs show `PartnerEventNormalized`. 5. Dashboard: Morning Run **Done / ⌚ Wearable**.
6. The challenge leaderboard counts the day (Analytics, DynamoDB). 7. Log in as `asha.demo@example.com`
   → Suggestions → accept "Move Morning Run to 07:00?" → the habit says 07:00.
8. CloudWatch: next step.
Also try the **rejected** path (Simulate "kayak" → Rejected with a reason) and the **tenant check**
(Postman's "Tenant isolation" folder → 403).
📸 the site on the cloudfront.net URL (dashboard + wearable events), the distribution's Origins and Behaviors tabs,
the bucket's Permissions tab (all public access blocked + the OAC policy).

---

## Step 15. Monitoring: alarms, dashboard, restart emails (20 min)

**15.1a Metric filters** (log lines → numbers). CloudWatch → **Log groups** → the group → **Metric filters** tab →
**Create metric filter** → Filter pattern = the word → Next → filter name `habitloop-<word>`, metric namespace
**`HabitLoop`**, metric name = the word, metric value **1**, default value **0** → Next → Create.

| Word | Log group(s) |
|---|---|
| `LoginFailed` | `/ecs/habitloop-user-service` |
| `WebhookSignatureInvalid` | `/ecs/habitloop-integration-service` |
| `EventFailed` | each of `/ecs/habitloop-activity-service`, `-challenge-`, `-integration-`, `-analytics-`, `-recommendation-service` (5 filters, same namespace and metric name) |

A new metric shows up in the alarm wizard once its log group has had new log lines (one wrong login is enough for
`LoginFailed`).

**15.1b Alarms.** For each row: CloudWatch → **Alarms → Create alarm** → **Select metric** → the metric(s) →
statistic and period → Conditions → Next. Additional configuration: **Datapoints to alarm** as in the table,
**Missing data → Treat missing data as good (not breaching)**. Notification: **In alarm** → SNS topic
`Habitloop-alerts`; **Add notification → OK** → the same topic. Next → name (and a short description) → Create.

| Alarm | Metric (Select metric → …) | Statistic, period | Condition | Datapoints |
|---|---|---|---|---|
| `habitloop-alb-latency` | ApplicationELB → Per AppELB Metrics → `habitloop-alb` **TargetResponseTime** | Average, 1 min | > 1 | 3 of 3 |
| `habitloop-alb-5xx` | ApplicationELB → Per AppELB Metrics → `habitloop-alb` **HTTPCode_Target_5XX_Count** | Sum, 5 min | ≥ 5 | 1 of 1 |
| `habitloop-login-failures` | HabitLoop → Metrics with no dimensions → **LoginFailed** | Sum, 5 min | ≥ 5 | 1 of 1 |
| `habitloop-event-failed` | HabitLoop → Metrics with no dimensions → **EventFailed** | Sum, 5 min | ≥ 1 | 1 of 1 |
| `habitloop-lambda-errors` | Lambda → By Function Name → `habitloop-partner-event-processor` **Errors** | Sum, 5 min | > 0 | 1 of 1 |
| `habitloop-queue-depth` | SQS → Queue Metrics → **ApproximateNumberOfMessagesVisible** of the 4 `habitloop-*-queue` (Maximum, 1 min) → **Add math → All functions → SUM** (`SUM(METRICS())`) → choose only the expression | – | > 10 | 3 of 3 |
| `habitloop-dlq-not-empty` | the same metric of the 5 `-dlq` queues (Maximum, 5 min) → **Add math** `SUM(METRICS())` | – | > 0 | 1 of 1 |
| `habitloop-running-tasks` | ECS/ContainerInsights → ClusterName, ServiceName → **RunningTaskCount** of the 6 services (Minimum, 1 min) → **Add math** `MIN(METRICS())` | – | < 1 | 2 of 2 |

What each alarm stands for:

| Alarm | Case study item | Fires when |
|---|---|---|
| `habitloop-alb-latency` | latency | ALB target response time > 1 s (average) for 3 minutes |
| `habitloop-alb-5xx` | API failures | ≥ 5 server errors in 5 minutes |
| `habitloop-login-failures` | authentication issues | ≥ 5 `LoginFailed` log lines in 5 minutes |
| `habitloop-queue-depth` | queue depth | > 10 messages waiting in the 4 queues for 3 minutes |
| `habitloop-dlq-not-empty` | queue depth (failed messages) | any message in a dead-letter queue |
| `habitloop-running-tasks` | service restarts | a service had 0 running tasks for 2 minutes |
| `habitloop-lambda-errors` | Lambda | the partner Lambda failed |
| `habitloop-event-failed` | (extra) | an event couldn't be published or handled |

**15.2 Restart emails** (instant, per stopped task). EventBridge → Rules → event bus **default** → Create rule
`habitloop-ecs-task-stopped` → Other → Custom pattern → paste `docs\aws\eventbridge\habitloop-rule-ecs-task-stopped.json` (filled in)
→ target **SNS topic `Habitloop-alerts`** → Create. It catches crashed containers, failed health checks and tasks you stop
by hand, but not normal deployments or scale-in.

**15.2b Topic policy.** If the console didn't offer to add the permission when you picked the SNS target: SNS →
`Habitloop-alerts` → **Edit → Access policy** → add a statement that allows principal `events.amazonaws.com` the action
`sns:Publish` on the topic, with condition `aws:SourceArn` = the ARN of `habitloop-ecs-task-stopped` → Save.

**15.3 Dashboard.** Fill `docs\aws\cloudwatch\habitloop-dashboard.json` (now `{{ALB_ARN_SUFFIX}}` is known too).
CloudWatch → Dashboards → Create **`habitloop-dashboard`** → cancel the widget picker → **Actions → View/edit source** →
paste the filled file → Update → **Save**.
It shows ALB traffic, latency and errors; CPU, memory and running tasks per service; queue and DLQ depth; the
Lambda; the log-based counters; and a table of the latest warnings and errors from all services.

✅ Check: CloudWatch → Alarms lists 8 `habitloop-*` alarms (OK or Insufficient data). 📸 the dashboard and the alarm list.

---

## Step 16. Demo checks: auto scaling, alarms, restart, logs (30 min, can be part of the recording)

**Auto scaling** (User Service; login is the CPU-heavy call because of the BCrypt password check). Postman → the
collection → **Variables**: `email` = `asha.demo@example.com`, `password` = the `DEMO_PASSWORD` → Save. Then the
**Login** request (folder 1) → **Run** → **Performance** tab → **20 virtual users**, duration **10 minutes**, load
profile **Fixed** → Run. After ~3–5 minutes CPU passes 60 %: ECS → `habitloop-user-service` → Events says "has started
1 tasks", and the task count goes to 2 (or 3). About 15 minutes after the load stops it goes back to 1.
📸 the service events and the CPU widget.

**Authentication alarm:** set the collection variable `password` to something wrong → **Run** the **Login** request
in the Collection Runner with **Iterations 8** → within ~5 minutes `habitloop-login-failures` is **In alarm** and
you get an email. Set `password` back afterwards. 📸 the alarm + the email.

**Restart:** ECS → `habitloop-challenge-service` → Tasks → select the task → **Stop**. You get the task-stopped email; ECS
starts a new task by itself within a minute. 📸 the email and the service's Events tab.

**One request across services (correlation ID):** CloudWatch → **Logs Insights** → choose the 6 `/ecs/habitloop-*` groups
and `/aws/lambda/habitloop-partner-event-processor` →
```
fields @timestamp, Service, @message
| filter @message like '<the X-Correlation-Id of a Simulate response, from the browser Network tab>'
| sort @timestamp asc
```
It shows the wearable event moving through Integration → Lambda → Activity → Analytics. 📸 the result.

---

## Step 17. Updating a service later

1. Code change → on the laptop `docker compose build <service>` → push it with the repository's **View push commands**
   (step 3.3) using a new tag, for example **v2**.
2. ECS → Task definitions → `habitloop-<service>-service` → the latest revision → **Create new revision** → in the
   container, change the image tag to `v2` → Create.
3. ECS → `habitloop-cluster` → the service → **Update service** → the new revision → **Update**. The rolling deployment
   starts the new task, waits for its health check, then stops the old one (the circuit breaker rolls back if it fails).

Website only: build `frontend-dist` again, upload it to the bucket as in step 14.2, then CloudFront → the
distribution → **Invalidations → Create invalidation** → `/*` (so the edge caches fetch the new files).

---

## Screenshot checklist

| # | Folder in `docs/screenshots/` | What |
|---|---|---|
| 01 | `budget/, sns/` | Budget `Habitloop-budget` and the confirmed SNS email subscription |
| 02 | `vpc/subnets/` | VPC resource map: 6 subnets, NAT, route tables |
| 03 | `vpc/security-groups/` | Inbound rules of `habitloop-alb-sg` (CloudFront prefix list), `habitloop-ecs-sg`, `habitloop-rds-sg` |
| 04 | `vpc/nacl/` | One NACL's inbound/outbound rules + subnet associations |
| 05 | `vpc/endpoints/` | S3 and DynamoDB gateway endpoints |
| 06 | `ecr/` | 6 repositories + one scan result |
| 07 | `rds/` | `habitloop-postgres`: Single-AZ, not public, encrypted, Secrets Manager credentials |
| 08 | `secrets-manager/` | The 3 secrets (names only) |
| 09 | `dynamodb/` | `habitloop-analytics`: keys, on-demand, TTL |
| 10 | `sqs/` | 9 queues; one with its DLQ (max receives 5) |
| 11 | `lambda/` | `habitloop-partner-event-processor`: dotnet10, trigger from EventBridge |
| 12 | `eventbridge/` | 5 rules on `habitloop-bus` + the Lambda rule's targets (retry + DLQ) |
| 13 | `iam/` | `habitloop-*` roles + the analytics task role's inline policy |
| 14 | `alb/` | Listener rules (paths → target groups) |
| 15 | `alb/target-groups/` | One target group with a healthy IP target |
| 16 | `ecs/` | Cluster `habitloop-cluster` with 6 services running |
| 17 | `ecs/` | A service's Service Connect configuration (`habitloop.local`) |
| 18 | `ecs/task-definition/` | A task definition: environment + secrets (ARNs only) |
| 19 | `ecs/` | Target tracking policy + scale-out event |
| 20 | `cloudfront/` | Origins (S3 with OAC + ALB) and Behaviors (`/api/*` first) |
| 21 | `s3/` | Bucket permissions: public access blocked, OAC bucket policy |
| 22 | `website/` | The website on the cloudfront.net URL (dashboard) |
| 23 | `website/` | Wearable events: Processed + Rejected |
| 24 | `cloudwatch/` | `habitloop-dashboard` |
| 25 | `cloudwatch/` | The 8 alarms (one In alarm after the test) |
| 26 | `cloudwatch/` | An alarm email from SNS |
| 27 | `cloudwatch/` | One correlation ID across services and the Lambda |

---

## Troubleshooting

| What you see | Likely cause → fix |
|---|---|
| Creating a resource fails with "explicit deny in a service control policy" | Free plan / spend-limit policy (step 0.1) → upgrade to the Paid plan, or raise the spend limit |
| Task stops with `ResourceInitializationError: unable to pull secrets or registry auth` | No route to the internet from the app subnets (NAT route missing in `habitloop-rt-private-app`, or the app NACL), or the execution role lacks `habitloop-read-secrets`, or an ARN in the task definition is wrong (compare it with the ARNs in Secrets Manager) |
| `CannotPullContainerError … not found` | Image tag missing in ECR (step 3) or wrong account/region in the image URI |
| Task stops with `exec format error` | Image CPU type ≠ task definition (`X86_64` vs `ARM64`, "Before you start" item 3) |
| Task stops, exit code **137** | Out of memory → create a new revision with 2 GB |
| Log: `Database not ready … (attempt n/10)` then the task stops | RDS not reachable: `habitloop-rds-sg` must allow 5432 from `habitloop-ecs-sg`; DB NACL rules; RDS status Available |
| Log: `password authentication failed` | The RDS secret was rotated after the task started → ECS → service → **Update → Force new deployment** |
| Log: `Database:Host is set, so these must be set too` | The task definition's secrets section is missing `Database__Username/Password` |
| Target **unhealthy**, "Health checks failed" | Wrong port/path (8080, `/health`) or `habitloop-ecs-sg` lacks 8080 from `habitloop-alb-sg`; also the app NACL rule 100 |
| Site works, every `/api/*` call gives **504** | CloudFront can't reach the ALB: `habitloop-alb-sg` must use the CloudFront **origin-facing** prefix list; the ALB origin must be **HTTP only** |
| `/api/*` gives **403 from CloudFront** (HTML page, not our JSON) | The `/api/*` behaviour doesn't allow POST/PUT/DELETE → allowed methods must be all 7 |
| Every API call is **401** while logged in | Origin request policy must be **AllViewer** (otherwise `Authorization` is dropped) |
| A page refresh on `/challenges/<id>` shows an S3 **AccessDenied** XML | `habitloop-spa-rewrite` not published, or not attached to the **default** behaviour (viewer request) |
| Wearable event stays **Received** | `habitloop-rule-partner-received` → Lambda: check the Lambda's logs. Lambda `AccessDenied` on PutEvents → its inline policy. Normalized but not Processed → queue access policy (step 7) or the integration task role |
| Messages pile up in a queue / DLQ fills | The consumer's log shows the `EventFailed` error; SQS `AccessDenied` → that service's task role |
| Service → service calls fail (`Name or service not known: challenge-service`) | Service Connect not on for that service, or the discovery/DNS name differs from `<service>` |
| Browser shows a blank page, console: "MIME type text/plain" | A `.js` file has the wrong content type: S3 → the file → **Edit metadata** → Content-Type `text/javascript` (or upload the site again from the console, step 14.2) |

---

## Teardown (after you submit)

Stop the hourly costs first, then delete the rest. In this order:

1. **CloudFront**: distribution → Disable → wait until deployed → Delete. Delete the function `habitloop-spa-rewrite` and the OAC.
2. **ECS**: each service → Delete (force). Cluster `habitloop-cluster` → Delete. Cloud Map → namespace `habitloop.local` → Delete.
   Task definitions → deregister (optional).
3. **ALB** `habitloop-alb` → Delete; then the 6 target groups.
4. **NAT Gateway** → Delete; then **Elastic IPs** → Release the NAT's address.
5. **RDS** `habitloop-postgres` → Delete, no final snapshot, don't keep automated backups (this also deletes its `rds!db-…` secret).
6. **Lambda** function; **EventBridge** rules (on `habitloop-bus` and `habitloop-ecs-task-stopped` on default), then the bus `habitloop-bus`.
7. **SQS**: the 9 queues. **DynamoDB**: `habitloop-analytics`.
8. **ECR**: the 6 repositories (delete with images). **S3**: empty the bucket, then delete it.
9. **CloudWatch**: dashboard, alarms, log groups (`/ecs/habitloop-*`, `/aws/lambda/habitloop-partner-event-processor`). **SNS** topic `Habitloop-alerts`.
10. **VPC**: endpoints, then **Delete VPC** (removes subnets, route tables, IGW, NACLs, security groups).
11. **Secrets**: Secrets Manager → `habitloop/jwt-key` → **Actions → Delete secret** → waiting period 7 days (the same for `habitloop/webhook-secret`).
12. **IAM** roles `habitloop-*` and the Lambda's role (free, but tidy). Keep the budget until the bill shows $0 extra.

✅ Check the next day: Billing → Bills shows no new usage for ECS, RDS, NAT or ELB.
