# HabitLoop frontend

An npm-workspace monorepo (same layout as the Recipe Planner):

| Folder | What |
|---|---|
| `packages/habitloop-ui` | **Stencil** Web Components: `<hl-activity-summary>`, `<hl-challenge-card>`, `<hl-partner-tile>`, `<hl-chart-widget>` (plain SVG), `<hl-streak-badge>`, `<hl-recommendation-card>`. Themed with `--hl-*` CSS variables. |
| `apps/web` | **SvelteKit 2** (Svelte 5 runes), static build (`adapter-static`, SPA fallback) for S3 + CloudFront. |

The browser only talks to `/api/*` on its own origin (nginx locally, CloudFront → ALB on AWS), so there is
no CORS and no API URL to configure.

## Commands (run in `frontend/`)

```powershell
npm install          # .npmrc points at the public npm registry (needed for the Docker build on the laptop)
npm run build        # Stencil library, then the SvelteKit app → apps/web/build
npm run check        # svelte-check (TypeScript)
npm run lint         # prettier + eslint (apps/web)
npm run dev          # Vite dev server on :5173; /api goes to whatever runs on :8080 (docker compose)
```

`npm start -w @habitloop/ui` serves a demo page with every component (`packages/habitloop-ui/src/index.html`).

## How the app is organised (`apps/web/src`)

| Where | What |
|---|---|
| `lib/api/client.ts` | `fetch` wrapper: adds the token and `X-Community-Id`, unwraps `ApiResponse`, throws `ApiError`; a 401 logs out. |
| `lib/api/habitloop.ts` | One function per public endpoint in `docs/contracts/api.md`. |
| `lib/types.ts` | TypeScript copies of the contract shapes. |
| `lib/state/*.svelte.ts` | Rune state classes: `session` (token in localStorage), `community` (switcher), `habits`, `dashboard` (10 s polling), `recommendations`, `notices`. |
| `lib/validation.ts` | Form checks mirroring the server rules, used as `$derived` errors. |
| `lib/components/stencil/*.svelte` | Thin wrappers: import the custom element, set object props and listen to its events in `$effect`. |
| `routes/` | `/login`, `/register`, `/onboarding`, `/dashboard`, `/habits`, `/habits/new`, `/habits/[id]`, `/challenges`, `/challenges/[id]`, `/communities`, `/integrations`, `/recommendations`, `/profile`. |

Forms call the API from the browser instead of using SvelteKit form actions, because a static site on S3 has no server
to run them (trade-off noted for the Scope & Assumptions document).

## Docker

`frontend/Dockerfile` (build context = repo root) builds everything with Node and puts the site into an nginx image
together with `local/nginx.conf`. docker compose uses it for the `nginx` service. For AWS, export just the files:

```powershell
docker build -f frontend/Dockerfile --target site --output type=local,dest=frontend-dist .
```

## Windows note

`npm run dev|build|preview` start Vite through `apps/web/scripts/vite.mjs`. It fixes the drive letter's case
(`c:\` → `C:\`). Without it, a terminal opened as `c:\...` makes the bundler include SvelteKit twice, and every
`redirect()` in a load function turns into "Internal Error".
