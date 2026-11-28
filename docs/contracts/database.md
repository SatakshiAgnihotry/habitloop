# Database contract (frozen)

One Postgres server (local container / one RDS instance), **one database per service**. A service never reads another
service's database. It calls that service's API instead. Names are snake_case (`EFCore.NamingConventions`).
Enum columns are stored as **strings** (`HasConversion<string>()`). Timestamps are `timestamptz` in UTC.
Schemas are created by EF Core migrations at startup (`Database__MigrateOnStartup=true`). On RDS, migrations also
create the database if it's missing.

Every database whose service consumes events also has:

| `processed_events` | type | notes |
|---|---|---|
| `event_id` | uuid PK | envelope `eventId` |
| `event_type` | varchar(64) | |
| `processed_at` | timestamptz | |

---

## users_db (User Service)

**users**
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| email | varchar(254) | **unique**, trimmed + lower-case |
| password_hash | varchar(100) | BCrypt |
| display_name | varchar(80) | |
| timezone | varchar(64) | IANA, default `Asia/Kolkata` |
| interests | text[] | `ActivityCategory` names |
| last_active_community_id | uuid null | UI hint |
| created_at, updated_at | timestamptz | |

---

## activity_db (Activity Service)

**habits**
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| user_id | uuid | index |
| name | varchar(80) | |
| description | varchar(500) null | |
| category | varchar(32) | `ActivityCategory` |
| frequency_type | varchar(16) | `FrequencyType` |
| days_of_week | text[] null | `DayOfWeek` names, SpecificDays only |
| times_per_week | smallint null | TimesPerWeek only |
| preferred_time | time null | local time |
| target_value | numeric(10,2) null | |
| target_unit | varchar(16) null | km / minutes / steps |
| start_date | date | user's local date at creation |
| is_archived | boolean | default false |
| archived_at | timestamptz null | |
| created_at, updated_at | timestamptz | |

**activity_logs**
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| habit_id | uuid FK → habits | |
| user_id | uuid | index (user_id, log_date) |
| log_date | date | user's local date |
| status | varchar(8) | Done / Missed |
| source | varchar(16) | Manual / Wearable |
| completed_at | timestamptz null | |
| local_hour | smallint null | 0–23 in the user's timezone |
| value | numeric(10,2) null | |
| unit | varchar(16) null | |
| provider | varchar(32) null | e.g. `mock-wearable` |
| external_event_id | varchar(100) null | |
| created_at, updated_at | timestamptz | |

Unique: (`habit_id`, `log_date`) and (`provider`, `external_event_id`) where not null.

**habit_challenge_links**: PK (`habit_id`, `challenge_id`); `community_id` uuid, `user_id` uuid, `created_at`.

**processed_events**

---

## challenge_db (Challenge Service)

Tables marked 🏘 have a `community_id` column and the **EF global query filter** `community_id = <active community>`.

**communities**
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| name | varchar(80) | |
| description | varchar(500) null | |
| category | varchar(32) null | |
| visibility | varchar(8) | Public / Private |
| invite_code | varchar(12) null | **unique**; private only; 8 chars, no look-alike characters |
| owner_user_id | uuid | |
| created_at | timestamptz | |

**community_memberships**: PK (`community_id`, `user_id`); `display_name` varchar(80), `role` varchar(8) Owner/Member,
`joined_at`. Index on `user_id`. (No global filter: it *is* the tenant check.)

**challenges** 🏘
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| community_id | uuid FK → communities | index |
| name | varchar(80) | |
| description | varchar(500) null | |
| category | varchar(32) | |
| visibility | varchar(8) | |
| start_date, end_date | date | |
| target_days | int | |
| created_by_user_id | uuid | |
| created_at | timestamptz | |

**challenge_participants** 🏘: PK (`challenge_id`, `user_id`); `community_id`, `display_name`, `joined_at`.

**challenge_invites** 🏘
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| challenge_id | uuid FK | |
| community_id | uuid | |
| inviter_user_id | uuid | |
| inviter_display_name | varchar(80) | |
| invitee_user_id | uuid | index |
| status | varchar(10) | Pending / Accepted / Declined |
| created_at | timestamptz | |
| responded_at | timestamptz null | |

Unique: (`challenge_id`, `invitee_user_id`) where status = Pending.

---

## integration_db (Integration Service)

**device_connections**
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| user_id | uuid | index |
| provider | varchar(32) | `mock-wearable` |
| external_user_id | varchar(100) | partner's user ID, generated on connect (`mw-xxxxxx`) |
| status | varchar(16) | Connected / Disconnected |
| connected_at | timestamptz | |
| disconnected_at | timestamptz null | |
| last_event_at | timestamptz null | |

Unique: (`provider`, `external_user_id`); one `Connected` row per (`user_id`, `provider`).

**raw_partner_events**
| column | type | notes |
|---|---|---|
| id | uuid PK | = `rawEventId` |
| provider | varchar(32) | |
| external_event_id | varchar(100) | |
| connection_id | uuid null | null if partner user unknown |
| user_id | uuid null | |
| activity_type | varchar(32) null | copied from the body for the UI |
| payload | jsonb | body exactly as received |
| status | varchar(16) | Received / Processed / Rejected |
| rejection_reason | varchar(300) null | |
| correlation_id | varchar(64) null | |
| received_at | timestamptz | |
| processed_at | timestamptz null | |

Unique: (`provider`, `external_event_id`). Index: (`user_id`, `received_at` desc).

**processed_events**

---

## recommendation_db (Recommendation Service)

**recommendations**
| column | type | notes |
|---|---|---|
| id | uuid PK | |
| user_id | uuid | index (user_id, status) |
| type | varchar(16) | `RecommendationType` |
| habit_id | uuid null | |
| habit_name | varchar(80) null | copied when the rule runs (added S3) |
| challenge_id | uuid null | |
| community_id | uuid null | |
| title | varchar(150) | |
| reason | varchar(500) | the "why" shown to the user |
| proposed_change | jsonb null | `{ "schedule": HabitSchedule }` |
| status | varchar(10) | New / Accepted / Dismissed |
| created_at | timestamptz | |
| responded_at | timestamptz null | |

At most one `New` row per (`user_id`, `type`, `habit_id`, `challenge_id`, `community_id`). Enforced in code **and** by a
partial unique index `WHERE status = 'New'` with `NULLS NOT DISTINCT`, which needs **PostgreSQL 15 or newer** (local: 17).

**recommendation_runs** (the background re-run after events)
| column | type | notes |
|---|---|---|
| user_id | uuid PK | |
| dirty_since | timestamptz null | set by events; the worker runs the rules once it's 10 s old, then clears it. Index |
| last_run_at | timestamptz null | |
| version | int | optimistic concurrency (only one ECS task runs a user) |

**processed_events**

---

## DynamoDB `habitloop-analytics` (Analytics Service)

On-demand table. Key: `pk` (string, partition) + `sk` (string, sort). TTL attribute: `ttl` (epoch seconds).
Every key starts with **`USER#`** or **`COMMUNITY#`** (tenant/user isolation), except the idempotency items.
S3 may add attributes and item types but **must keep these prefixes**.

| pk | sk | What it holds |
|---|---|---|
| `USER#<userId>` | `HABIT#<habitId>` | habit copy (name, category, schedule, startDate, archivedOn) + currentStreak, longestStreak, lastDoneDate, totalDone |
| `USER#<userId>` | `HABIT#<habitId>#DAY#<yyyy-MM-dd>` | status, localHour, source for that day |
| `USER#<userId>` | `SUMMARY` | user-level counters (e.g. recommendationsAccepted) |
| `COMMUNITY#<cid>#CHALLENGE#<chid>` | `META` | challengeName, category, startDate, endDate, targetDays |
| `COMMUNITY#<cid>#CHALLENGE#<chid>` | `USER#<userId>` | displayName, daysCompleted, lastDoneDate |
| `COMMUNITY#<cid>#CHALLENGE#<chid>` | `USER#<userId>#DAY#<yyyy-MM-dd>` | marker so a day is counted once |
| `COMMUNITY#<cid>` | `WEEK#<monday yyyy-MM-dd>#USER#<userId>` | done count and category counts that week (cohorts) |
| `EVENT#<eventId>` | `EVENT` | idempotency marker, `ttl` = +7 days |

Locally the table is created by the Analytics Service on startup (`DynamoDb__CreateTableOnStartup=true`). DynamoDB Local keeps
its data on disk in the `dynamodata` volume, like Postgres. On AWS it's created in the console (on-demand,
TTL on `ttl`).

**As built** (same prefixes; details added):
- Totals (streaks, completion, leaderboard days, cohort counts) are **worked out when read**, not stored as counters, so
  events handled at the same moment can't lose updates. So the `HABIT#` item holds the habit copy only
  (`name`, `category`, `startDate`, `schedule` as JSON, `archivedOn`, `scheduleV`, `rev`), and the challenge
  `USER#` item holds `displayName` and `joinedAt`.
- `HABIT#<habitId>#DAY#<date>`: `status`, `localHour` (Done with a real time only), `source`, `logId`, `v`.
- Challenge day marker: sk `USER#<userId>#DAY#<date>#HABIT#<habitId>`, `status` (one per linked habit; a day counts once).
- Cohorts: sk `WEEK#<monday>#USER#<userId>#LOG#<logId>` on `COMMUNITY#<cid>`, with `status`, `category`, `date`
  (one per log of a habit linked to that community's challenges).
- `SUMMARY`: `recommendationsAccepted` and `accepted<Type>` counters.
- Every event-written item has `v` (event time in UTC ticks); writes use `attribute_not_exists(pk) OR v < :v`.
  Read-modify-write items (`HABIT#`, `SUMMARY`) use `rev` as an optimistic lock.
