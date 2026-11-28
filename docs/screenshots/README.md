# AWS screenshots

Screenshots from the checklist in `docs/AWS_DEPLOYMENT_GUIDE.md` ("Screenshot checklist"), grouped by AWS service.
Before committing, check that none shows a secret value, an access key or an email address (the budget and SNS
screenshots have the email covered).

```
budget/             Habitloop-budget ($10 monthly) and its alerts
sns/                topic Habitloop-alerts with the confirmed email subscription
vpc/
  subnets/          resource map: public subnets → IGW, app subnets → NAT
  endpoints/        S3 and DynamoDB gateway endpoints
  security-groups/  habitloop-alb-sg, habitloop-ecs-sg, habitloop-rds-sg (inbound rules)
  nacl/             the 3 NACLs: inbound, outbound, subnet associations
ecr/                the 6 repositories, an image with tag v1, its scan result (0 findings)
rds/                habitloop-postgres: summary, connectivity & security, configuration
secrets-manager/    the 3 secrets (jwt-key, webhook-secret, rds!db-…)
dynamodb/           habitloop-analytics: keys, on-demand, TTL on (ttl), encryption
sqs/                the 9 queues, activity queue's DLQ (max receives 5) and access policy
lambda/             habitloop-partner-event-processor: runtime + handler, memory/timeout, EVENT_BUS_NAME, role
eventbridge/        classic bus habitloop-bus and its 5 rules; partner-received rule's target (retry 1 h / 3, DLQ)
iam/                the habitloop-* roles; execution role (managed + habitloop-read-secrets); each task role's inline policy
alb/                habitloop-alb: listener (default 404 JSON), listener rules (paths → target groups),
                    network mapping (2 public subnets), security group
  target-groups/    the 6 target groups, each with one Healthy IP target on 8080
ecs/                cluster with 6 services running; activity service: configuration, load balancer, Service Connect
                    (habitloop.local), auto scaling; user service's target tracking policy (CPU 60 %)
  task-definition/  the 6 task definitions; activity's overview (task + execution role), size (0.25 vCPU / 1 GB),
                    environment and secrets (ARNs only)
cloudfront/         the distribution, its Origins (S3 with OAC + ALB) and Behaviors (/api/* first)
s3/                 the frontend bucket: objects, permissions (public access blocked + OAC bucket policy)
website/            the site on the cloudfront.net URL: dashboard, wearable events Processed and Rejected
cloudwatch/         habitloop-dashboard and the alarm list
  alarm-emails/     SNS emails from the habitloop-* alarms (INSUFFICIENT_DATA → OK when they were created)
```
