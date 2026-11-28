# syntax=docker/dockerfile:1
# HabitLoop website: builds the Stencil library and the SvelteKit app with Node, then serves the static
# files with nginx, which also routes /api/* to the services (local "CloudFront + ALB", local/nginx.conf).
# Build context = the repo root, like the .NET services. docker compose builds this as the "nginx" service.
#
# Static files only (for S3 + CloudFront on AWS), no Node needed on the laptop:
#   docker build -f frontend/Dockerfile --target site --output type=local,dest=frontend-dist .

FROM node:24-bookworm-slim AS build
WORKDIR /src/frontend

# 1) Dependencies only, so this layer is cached until a package.json or the lock file changes.
#    .npmrc points npm at the public registry (the lock file has public URLs only).
COPY frontend/package.json frontend/package-lock.json frontend/.npmrc ./
COPY frontend/packages/habitloop-ui/package.json packages/habitloop-ui/
COPY frontend/apps/web/package.json apps/web/
RUN npm ci --no-audit --no-fund

# 2) Sources, then build: Stencil components first, then the SvelteKit app (writes apps/web/build)
COPY frontend/ ./
RUN npm run build

# Just the static site (see the `--target site --output` command above)
FROM scratch AS site
COPY --from=build /src/frontend/apps/web/build/ /

# Default target: nginx with the site and the API routes
FROM nginx:1.27-alpine AS web
COPY local/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/frontend/apps/web/build/ /usr/share/nginx/html/
