# Seed: demo data

Creates a small demo world **through the public API**, like real users would, so every event flows (Analytics fills
DynamoDB, Recommendation recalculates in the background). It takes about 250 API calls.

| What | Details |
|---|---|
| Users | `asha.demo@example.com` (main demo account), `ravi.demo@`, `meera.demo@`, `kiran.demo@`, all `Asia/Kolkata`. Password = `DEMO_PASSWORD` from `.env` |
| Communities | **Pune Runners** (public, Running), **Mindful Mornings** (private, Yoga; Asha joins with the code), **Weekend Cyclists** (public, Cycling; Asha is *not* a member) |
| Challenges | **30-day 5K streak** (Pune Runners, started 20 days ago; Ravi, Asha, Kiran), **Monsoon 10K** (starts in 3 days; Asha not joined), **21 days of yoga** (private; Meera invites Asha, Asha accepts) |
| History | 8 habits that started 28 days ago, with Done/Missed logs every day up to yesterday (today is left for the live demo). Fixed patterns, so it looks the same every time |
| Wearable | Asha has the Mock Wearable connected, ready for "Simulate workout" |

Shaped so that **every recommendation rule fires for Asha** (about 30 seconds after seeding):

| Rule | Why it fires |
|---|---|
| Timing | Morning Run is planned for 18:00 but done around 07:00 → "Move Morning Run to 07:00?" |
| WeakWeekday | Yoga (Mon/Wed/Fri/Sun): 3 of 4 Sundays missed, extra Saturday sessions → "Swap Sunday for Saturday for Yoga?" |
| Frequency (lower) | Read 20 pages, daily but ~40% done → "Lower Read 20 pages to 3 times a week?" |
| Frequency (raise) | Drink 2L water, 3× a week but done almost daily → "Raise Drink 2L water to 4 times a week?" |
| Challenge | Monsoon 10K matches her Running habit |
| Community | Weekend Cyclists matches her Cycling interest |



## Run

```powershell
docker compose up --build -d          # wait until the services are up
docker compose run --rm seed           # uses HABITLOOP_URL=http://nginx and DEMO_PASSWORD from .env
```

Without Docker (needs the .NET SDK and a running HabitLoop):

```powershell
$env:DEMO_PASSWORD = '<your demo password>'
dotnet run --project tools/seed -- --url http://localhost:8080
```

Against AWS: `--url https://<distribution>.cloudfront.net`.

Running it again is safe: if Asha already exists it stops and changes nothing. To start over locally:
`docker compose down -v` (deletes **all** local data, Postgres and DynamoDB), then `up --build` and seed again.
