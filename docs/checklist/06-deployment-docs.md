# Part 6: Docker, deployment, documentation and final review (Phases 11–12)

[Index](README.md) · [Part 1](01-planning-setup.md) · [Part 2](02-domain-infrastructure.md) · [Part 3](03-auth-application-api.md) · [Part 4](04-features.md) · [Part 5](05-validation-testing.md) · **Part 6**

---

## Phase 11: Docker and deployment

#### [x] DEP-001: Dockerfile

- **Description:** A small, secure image of the API.
- **Steps:**
  1. Multi-stage: `sdk` image restores (project files copied first, for layer caching) and publishes; `aspnet` image runs.
  2. Alpine runtime; run as the non-root `app` user (`USER $APP_UID`); port 8080.
  3. `HEALTHCHECK` calling `/health/live`.
  4. `ASPNETCORE_ENVIRONMENT=Production` by default.
- **Where:** `Dockerfile`.
- **Depends on:** API-005.
- **Acceptance criteria:** `docker build .` succeeds; the container reports healthy; image under ~200 MB.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done (184 MB).

#### [x] DEP-002: `.dockerignore`

- **Description:** Keep build output, tests, git history and local secrets out of the build context.
- **Where:** `.dockerignore`.
- **Depends on:** DEP-001.
- **Acceptance criteria:** `appsettings.Development.json` and `.env` files aren't in the image.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DEP-003: Docker Compose for local development

- **Description:** PostgreSQL alone (for `dotnet run`) or the whole stack in containers.
- **Steps:** `postgres` with a volume and health check; `api` built from the Dockerfile, `depends_on` healthy postgres,
  dev-only settings, port 8080.
- **Where:** `docker-compose.yml`.
- **Depends on:** DEP-001, ENV-003.
- **Acceptance criteria:** `docker compose up -d --build` → Swagger at http://localhost:8080/swagger.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DEP-004: Production Compose stack with a PostgreSQL container

- **Description:** Caddy → API → PostgreSQL on one host; only Caddy publishes ports.
- **Steps:** `restart: unless-stopped`; an internal network; named volumes for data and certificates; required
  variables with `${VAR:?message}`.
- **Where:** `deploy/docker-compose.prod.yml`.
- **Depends on:** DEP-001.
- **Acceptance criteria:** `docker compose ... config` validates; API and database have no published ports.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DEP-005: Production environment configuration

- **Description:** All production settings from environment variables; secrets only on the server.
- **Steps:** `deploy/.env.example` documents every variable; `deploy/.env` is git-ignored; .NET reads `Section__Key`
  variables.
- **Where:** `deploy/.env.example`, `.gitignore`.
- **Depends on:** DEP-004, AUTH-003.
- **Acceptance criteria:** Compose refuses to start without the required secrets.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DEP-006: HTTPS

- **Description:** Automatic certificates and http → https redirect.
- **Steps:** Caddy with `{$API_DOMAIN}` gets and renews a Let's Encrypt certificate; security headers; proxies to
  `api:8080`.
- **Where:** `deploy/Caddyfile`.
- **Depends on:** DEP-004.
- **Acceptance criteria:** `curl -I http://<domain>` → 308 to https; the certificate is valid.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done (rehearsed locally with `API_DOMAIN=localhost`).

#### [x] DEP-007: Reverse-proxy awareness, HSTS and HTTPS redirection

- **Description:** Behind Caddy, the API sees Caddy's IP and plain http unless it trusts forwarded headers.
- **Steps:** `ReverseProxy:Enabled` → `ForwardedHeadersOptions` (`X-Forwarded-For`, `-Proto`), `UseForwardedHeaders()`
  first; `UseHsts()` outside Development; only enable when the API is reachable through the proxy alone.
- **Where:** `API/Infrastructure/ProductionHosting.cs`, `API/Program.cs`.
- **Depends on:** DEP-004.
- **Acceptance criteria:** `ProductionHostingTests`; spoofed `X-Forwarded-For` from clients doesn't bypass the rate
  limit.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [ ] DEP-008: Production database migrations

- **Description:** Migrating on startup is fine for one instance (current setup). With several instances or a managed
  platform, migrate once, as a deployment step, before the new version starts.
- **Steps:**
  1. Keep `MigrateOnStartup=true` for the single-host Compose deployment (document the trade-off: done).
  2. For more instances: build an EF migration bundle (`dotnet ef migrations bundle --self-contained -r linux-musl-x64`)
     in CI, run it as a one-off job before rolling out, and set `MigrateOnStartup=false`.
  3. Write every migration to be backward compatible with the previous app version (add columns nullable first, drop
     later), so old and new versions can run during a rollout.
  4. Take a backup (`pg_dump`) before applying migrations in production.
- **Where:** `.github/workflows/`, `deploy/`, README.
- **Depends on:** DB-007, DEP-009.
- **Acceptance criteria:** a documented, tested way to migrate production without the app racing itself.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** Optional (single instance) / MVP (several instances)
- **In this repo:** partly: migrate on startup, documented.

#### [x] DEP-009: CI pipeline

- **Description:** Build and test every push and pull request.
- **Steps:** GitHub Actions: checkout, `setup-dotnet` from `global.json`, restore, build Release, test (Testcontainers
  uses the runner's Docker), upload test results.
- **Where:** `.github/workflows/ci.yml`.
- **Depends on:** TEST-005.
- **Acceptance criteria:** a failing test fails the run; status badge in the README.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done (runs once the repo is pushed: ENV-005).

#### [x] DEP-010: Publish the image

- **Description:** CI builds the image and pushes it to GitHub Container Registry on `main`.
- **Steps:** `docker/login-action` with `GITHUB_TOKEN`, `metadata-action` tags `latest` and `sha-<commit>`,
  `build-push-action` with GitHub Actions cache; `packages: write` permission on that job only.
- **Where:** `.github/workflows/ci.yml`.
- **Depends on:** DEP-009, DEP-001.
- **Acceptance criteria:** `ghcr.io/<owner>/jobtracker-api:latest` exists after a push to main.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done (not yet run).

#### [ ] DEP-011: Provision a server and a domain

- **Description:** Somewhere public to run the stack.
- **Steps:**
  1. A small Linux VM (1 vCPU, 1–2 GB RAM is enough): DigitalOcean, Hetzner, AWS Lightsail, Azure, etc.
  2. Harden it: SSH keys only, a non-root user, firewall allowing 22, 80, 443 only, automatic security updates.
  3. Install Docker Engine and the Compose plugin.
  4. A domain or subdomain with an `A` (and `AAAA`) record pointing at the server.
- **Where:** your hosting account and DNS provider.
- **Depends on:** nothing in code.
- **Acceptance criteria:** `ssh` works with a key; `dig <domain>` returns the server's IP.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** partly: **decision (17 Dec 2026): free hosting instead of a server**: Render for the API, Neon
  for PostgreSQL, Vercel for the frontend, on their default domains, so no VM or DNS. [`render.yaml`](../../render.yaml)
  and the README's "Free hosting" section are ready; the accounts aren't created yet.

#### [ ] DEP-012: Deploy the API

- **Description:** Run the production stack and check it.
- **Steps:** follow README → Deployment: clone, create `deploy/.env` with generated secrets, `docker compose -f
  deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build`; then smoke test: `/health/ready`, Swagger,
  register, create a company; run the Postman collection against the public URL; replace the README's "not deployed
  yet" line with the URL.
- **Where:** the server; `README.md`.
- **Depends on:** DEP-011, ENV-005, TEST-014.
- **Acceptance criteria:** `https://<domain>/health/ready` returns Healthy from anywhere; Newman passes against it.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** not started. With the free-hosting plan: create the Neon database, then the Render Blueprint
  (README → Free hosting); the URL is `https://jobtracker-api.onrender.com` unless Render assigns another.

#### [ ] DEP-013: Production health monitoring

- **Description:** Know when it's down before a reviewer does.
- **Steps:** a free external uptime monitor (UptimeRobot, Better Stack, etc.) polling `/health/ready` every few minutes
  with email alerts; Docker restarts unhealthy containers (`restart: unless-stopped` plus health checks).
- **Where:** monitoring service.
- **Depends on:** DEP-012.
- **Acceptance criteria:** stopping the database triggers an alert.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started (health endpoints exist).

#### [ ] DEP-014: Backups and restore test

- **Steps:** a nightly cron job on the server: `docker compose exec -T postgres pg_dump -U jobtracker jobtracker | gzip >
  backups/$(date +%F).sql.gz`, keep 14 days, copy off the server (object storage); **test a restore** into a scratch
  database once.
- **Where:** server crontab; README.
- **Depends on:** DEP-012.
- **Acceptance criteria:** a restore from last night's backup works.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** partly: the backup command is documented.

#### [ ] DEP-015: Continuous deployment

- **Description:** Deploy automatically after CI passes on `main`.
- **Steps:** a `deploy` job (needs `image`), using an SSH deploy key stored as a GitHub secret and a protected
  `production` environment: `ssh server 'cd jobtracker && docker compose ... pull api && docker compose ... up -d'`;
  set `API_IMAGE` in `deploy/.env` so the server pulls the published image instead of building.
- **Where:** `.github/workflows/ci.yml` (or `deploy.yml`).
- **Depends on:** DEP-010, DEP-012.
- **Acceptance criteria:** merging to main updates production; a failed health check is visible in the run.
- **Priority:** Low · **Difficulty:** Medium · **Scope:** Optional
- **In this repo:** not started.

---

## Phase 12: Documentation and final review

#### [x] DOC-001: README

- **Description:** Overview, features, tech stack, architecture, ERD, installation, environment variables, API docs
  link, Postman, testing, deployment, screenshots.
- **Where:** `README.md`.
- **Depends on:** most tasks.
- **Acceptance criteria:** a stranger can run the project from the README alone.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done (committed and pushed in `f59939a`).

#### [x] DOC-002: Architecture and request-flow diagrams

- **Where:** README (Mermaid).
- **Acceptance criteria:** render on GitHub.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOC-003: Database ERD

- **Where:** README (Mermaid `erDiagram`, from the migrations).
- **Acceptance criteria:** matches the schema.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOC-004: Swagger UI screenshots

- **Where:** `docs/images/`, README → Screenshots.
- **Acceptance criteria:** show real requests and responses.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOC-005: Postman collection

- **Description:** Every endpoint, example bodies, tests, an end-to-end order, a local environment.
- **Where:** `postman/`.
- **Depends on:** Phase 8.
- **Acceptance criteria:** runs green with Newman (TEST-014).
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done, but see TEST-014 (not yet run).

#### [x] DOC-006: OpenAPI descriptions

- **Description:** Summaries, remarks and response types on every action.
- **Where:** controllers.
- **Acceptance criteria:** Swagger shows descriptions and every status code.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] DOC-007: Commit and push the documentation

- **Steps:** commit the README restructure, `docs/images/` and this checklist; push (ENV-005); check the README renders
  on GitHub (Mermaid diagrams, images, collapsible sections).
- **Depends on:** ENV-005.
- **Acceptance criteria:** the GitHub page shows everything correctly.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** partly: the docs are committed and pushed (`f59939a` on `origin/main`). The repository is private
  by choice; left open until the owner checks the README renders on GitHub.

#### [ ] DOC-008: Licence

- **Steps:** add a `LICENSE` file (MIT is common for portfolio projects); mention it in the README.
- **Acceptance criteria:** GitHub shows the licence.
- **Priority:** Low · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

#### [ ] DOC-009: Keep docs in step with new features

- **Description:** Each new feature updates the README endpoint table, environment variables, Postman collection and
  `.http` file in the same commit.
- **Acceptance criteria:** no endpoint missing from the README or Postman (compare with Swagger).
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** ongoing.

#### [ ] REV-001: Security review

- **Description:** A deliberate pass over security before calling it done.
- **Steps:** check: secrets not in git history; dependencies (`dotnet list package --vulnerable --include-transitive`,
  Dependabot enabled on GitHub); every endpoint protected (TEST-008); isolation (TEST-009); no stack traces; rate
  limiting on; HTTPS + HSTS; tokens short-lived; CORS restrictive (API-007); passwords and tokens not logged
  (VAL-008); Docker runs non-root; database not exposed publicly; supported runtime (ENV-007).
- **Where:** whole repo; GitHub settings.
- **Depends on:** ENV-007, VAL-008, API-007.
- **Acceptance criteria:** no known vulnerable packages; each item above checked off.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** not started.

#### [ ] REV-002: Code review and clean-up

- **Steps:** remove dead code and TODOs; consistent naming; no compiler warnings; run `dotnet format --verify-no-changes`
  (add it to CI); review each controller is thin and each service method has tests.
- **Depends on:** all features.
- **Acceptance criteria:** clean build, formatter passes, no warnings.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

#### [ ] REV-003: Final production-readiness review

- **Description:** Walk through the [production-readiness checklist](README.md#final-production-readiness-checklist)
  in the index and tick every item.
- **Depends on:** DEP-012, REV-001.
- **Acceptance criteria:** every item ticked, or consciously deferred with a reason in the README.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.
