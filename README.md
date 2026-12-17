# JobTracker

[![CI](https://github.com/Tastai44/JobTracker/actions/workflows/ci.yml/badge.svg)](https://github.com/Tastai44/JobTracker/actions/workflows/ci.yml)
![.NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet)
![PostgreSQL 17](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-ready-2496ED?logo=docker&logoColor=white)

A REST API for keeping track of a job search: the companies you apply to, each application as it moves from wishlist
to offer, the interviews along the way, notes, and a dashboard of how the search is going.

It's built with ASP.NET Core 9 and PostgreSQL following Clean Architecture. The business rules (such as which status
changes are allowed, or when an interview can be scheduled) live in a domain model with no framework dependencies.
Every user sees only their own data. The API is covered by 437 automated tests, documented with OpenAPI and a
Postman collection, and ships as a Docker image with an HTTPS-ready production stack.

> **Live API:** not deployed yet. See [Deployment](#deployment) to run your own; once it's live, Swagger UI is at
> `https://<your-domain>/swagger`.

**Contents:** [Features](#features) · [Technology stack](#technology-stack) · [Architecture](#architecture) ·
[Database](#database) · [Installation](#installation) · [Environment variables](#environment-variables) ·
[API documentation](#api-documentation) · [Postman collection](#postman-collection) · [Testing](#testing) ·
[Deployment](#deployment) · [Screenshots](#screenshots) · [Development checklist](docs/checklist/README.md)

## Features

- **Accounts and security**: registration and login with ASP.NET Core Identity and JWT bearer tokens; account lockout
  after repeated failures; per-IP rate limiting on sign-in; every user sees only their own data (another user's ids
  return 404).
- **Companies**: create, edit and delete the employers you apply to; names are unique per user, ignoring case.
- **Applications**: job title, link, location, work mode, employment type and salary range, moving through an
  enforced status workflow (Wishlist → Applied → Interviewing → Offer → Accepted, plus Rejected, Declined and
  Withdrawn), with the full status history recorded.
- **Interviews**: schedule, reschedule and record outcomes; clashes and interviews before the applied date are
  rejected; the first interview moves an application to Interviewing; upcoming interviews across all applications.
- **Notes**: a timestamped note log per application, editable even after the application is closed.
- **Search, filters, sorting and paging** on every list, backed by indexes (including trigram indexes for search).
- **Dashboard**: totals, counts per status, response, interview and offer rates, interview outcomes, applications
  per month and the next interviews.
- **Consistent errors**: RFC 7807 problem details for every error, field-level validation messages, 409 for
  business-rule conflicts, and optimistic concurrency so simultaneous edits can't overwrite each other.
- **Documentation**: OpenAPI document with Swagger UI, and a Postman collection that runs every endpoint end to end.
- **Quality and delivery**: 437 domain, service and integration tests (against real PostgreSQL); Docker image;
  production Compose stack with automatic HTTPS; GitHub Actions CI that tests and publishes the image.

## Technology stack

| Area | Technology |
|------|------------|
| Runtime and web | .NET 9, ASP.NET Core 9 (controllers), built-in rate limiting |
| Data | PostgreSQL 17, Entity Framework Core 9, Npgsql 9, `pg_trgm` |
| Authentication | ASP.NET Core Identity, JWT bearer tokens (HMAC-SHA256) |
| Validation | FluentValidation 12 |
| API documentation | Microsoft.AspNetCore.OpenApi (OpenAPI 3), Swagger UI |
| Testing | xUnit, Testcontainers (PostgreSQL), `WebApplicationFactory`, SQLite in memory, `FakeTimeProvider`, Postman / Newman |
| Delivery | Docker (multi-stage Alpine image), Docker Compose, Caddy 2 (HTTPS via Let's Encrypt), GitHub Actions, GitHub Container Registry |

## Architecture

Dependencies point inwards: the domain knows nothing about persistence or HTTP.

```mermaid
flowchart LR
    API["<b>JobTracker.API</b><br/>controllers, auth (JWT),<br/>error handling, rate limiting"]
    APP["<b>JobTracker.Application</b><br/>services, DTOs, validators,<br/>IApplicationDbContext, ICurrentUser"]
    INF["<b>JobTracker.Infrastructure</b><br/>EF Core + Npgsql, migrations,<br/>Identity, token issuing"]
    DOM["<b>JobTracker.Domain</b><br/>entities, status workflow,<br/>business rules"]
    API --> APP
    API --> INF
    INF --> APP
    APP --> DOM
    INF --> DOM
```

A request, e.g. `POST /api/applications/{id}/status`:

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API (controller)
    participant S as JobApplicationService
    participant D as JobApplication (domain)
    participant DB as PostgreSQL
    C->>A: bearer token + JSON body
    A->>A: authenticate (JWT), bind, validate
    A->>S: ChangeStatusAsync(id, request)
    S->>DB: load application (filtered to the token's user)
    S->>D: ChangeStatus(...)
    D-->>S: rule broken → BusinessConflictException
    S->>DB: SaveChanges (xmin concurrency check)
    S-->>A: ApplicationDto
    A-->>C: 200 JSON, or problem details (4xx)
```

Deployed with [`deploy/docker-compose.prod.yml`](deploy/docker-compose.prod.yml):

```mermaid
flowchart LR
    U(("Clients")) -- "HTTPS :443<br/>(:80 redirects)" --> CADDY
    subgraph host["Docker host"]
        CADDY["<b>caddy</b><br/>TLS (Let's Encrypt),<br/>reverse proxy"]
        subgraph backend["internal network (no published ports)"]
            API["<b>api</b><br/>ASP.NET Core :8080<br/>non-root container"]
            PG[("<b>postgres</b> 17<br/>volume: pgdata")]
        end
        CADDY -- "HTTP + X-Forwarded-For/-Proto" --> API
        API -- "Npgsql" --> PG
    end
    GH["GitHub Actions"] -. "tests, then image to ghcr.io" .-> API
```

### Solution structure

```
src/
  JobTracker.Domain          Entities, enums, value objects and business rules (no dependencies)
  JobTracker.Application     Use cases and interfaces (→ Domain)
  JobTracker.Infrastructure  Persistence and external services (→ Application, Domain)
  JobTracker.API             HTTP API / composition root (→ Application, Infrastructure)
tests/
  JobTracker.Domain.Tests
  JobTracker.Application.Tests
  JobTracker.API.IntegrationTests
postman/                     Postman collection and local environment
deploy/                      Production Docker Compose stack, Caddy (HTTPS) config, environment template
.github/workflows/ci.yml     Build, test, and publish the container image
Dockerfile                   API image
docker-compose.yml           Local stack: PostgreSQL (+ the API in a container)
```

## Domain model

- **Company**: owner, name (unique per owner, case-insensitive), website, industry, location and notes.
- **JobApplication** (aggregate root): owner, company (by id), job title, URL, location, work mode, employment type,
  salary range, notes, status, applied date, interviews and status history.
- **Interview**: type, scheduled time, location, notes and outcome. Managed only through its `JobApplication`.
- **ApplicationNote**: a timestamped entry in an application's note log (separate from the single `notes` field). Managed only through its `JobApplication`.
- **StatusChange**: audit record of each status transition.
- **SalaryRange** (value object): optional min/max with a 3-letter ISO currency code.

### Status workflow

| From         | Allowed next statuses                      |
|--------------|--------------------------------------------|
| Wishlist     | Applied, Withdrawn                         |
| Applied      | Interviewing, Offer, Rejected, Withdrawn   |
| Interviewing | Offer, Rejected, Withdrawn                 |
| Offer        | Accepted, Declined, Rejected               |
| Accepted / Declined / Rejected / Withdrawn | — (terminal) |

Business rules:

- A company name and a job title are required (max 200 characters each); an application must reference an existing company; the job URL must be an absolute http/https URL.
- Only the transitions above are allowed. Accepted, Declined, Rejected and Withdrawn are terminal (closed).
- Every transition is recorded in the status history (from, to, time, optional note); rejected transitions are not.
- Interviews can only be scheduled while Applied or Interviewing. Scheduling the first one moves the application to Interviewing.
- Interviews cannot be scheduled before the applied date.
- Two pending interviews of the same application can't start in the same minute.
- Only pending interviews can be edited or rescheduled; interviews can only be edited or deleted while the application is open.
- An interview's outcome can be recorded once; after that it can't be rescheduled.
- Closing an application cancels its pending interviews.
- Closed applications can't be edited, except for notes (the `notes` field and the note log).
- A company can't be deleted while it still has applications.

## Database

PostgreSQL 17 through EF Core (Npgsql), with snake_case names. Every company and application belongs to a user;
interviews, status changes and notes belong to an application.

```mermaid
erDiagram
    users ||--o{ companies : owns
    users ||--o{ job_applications : owns
    companies ||--o{ job_applications : "applied to"
    job_applications ||--o{ interviews : has
    job_applications ||--o{ status_changes : records
    job_applications ||--o{ application_notes : has

    users {
        uuid id PK
        varchar email "unique, also the user name"
        text password_hash
        timestamptz lockout_end
        int access_failed_count
        timestamptz created_at_utc
    }
    companies {
        uuid id PK
        uuid owner_id FK "users"
        varchar name "max 200"
        varchar normalized_name "unique per owner"
        varchar website
        varchar industry
        varchar location
        varchar notes
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }
    job_applications {
        uuid id PK
        uuid owner_id FK "users"
        uuid company_id FK "companies, same owner"
        varchar job_title "max 200"
        varchar job_url
        varchar location
        varchar work_mode "enum as text"
        varchar employment_type "enum as text"
        numeric salary_min
        numeric salary_max
        char salary_currency "ISO 4217"
        varchar status "workflow status"
        date applied_on
        timestamptz closed_at_utc "set when closed"
        varchar notes
        xid xmin "concurrency token"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }
    interviews {
        uuid id PK
        uuid job_application_id FK
        varchar type
        timestamptz scheduled_at_utc
        varchar location
        varchar outcome "Pending, Passed, Failed, Cancelled"
        varchar notes
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }
    status_changes {
        uuid id PK
        uuid job_application_id FK
        varchar from_status
        varchar to_status
        varchar note
        timestamptz changed_at_utc
    }
    application_notes {
        uuid id PK
        uuid job_application_id FK
        varchar content "max 4000"
        timestamptz created_at_utc
        timestamptz updated_at_utc
    }
```

The Identity tables for claims, logins and tokens are left out of the diagram.

### Tables

The schema lives in
`src/JobTracker.Infrastructure/Persistence` (`ApplicationDbContext`, one `IEntityTypeConfiguration` per entity, `Migrations/`).

| Table              | Notes                                                                                   |
|--------------------|-----------------------------------------------------------------------------------------|
| `users`            | ASP.NET Core Identity accounts (plus `user_claims`, `user_logins`, `user_tokens`). Unique index on `normalized_user_name`; the user name is the email. |
| `companies`        | FK `owner_id` → `users`, cascade delete. Unique index on `(owner_id, normalized_name)` (upper-cased name). |
| `job_applications` | Aggregate root. FK `owner_id` → `users`, cascade delete. FK `(company_id, owner_id)` → `companies(id, owner_id)`, no action on delete, so an application's company always has the same owner. `SalaryRange` is an owned type (`salary_min`, `salary_max`, `salary_currency`). |
| `interviews`       | FK `job_application_id` → `job_applications`, cascade delete.                            |
| `status_changes`   | FK `job_application_id` → `job_applications`, cascade delete.                            |
| `application_notes`| FK `job_application_id` → `job_applications`, cascade delete. Content can't be blank (check constraint). |

- Enums are stored as strings, each limited to known values by a check constraint.
- Check constraints also cover the salary range (non-negative, min ≤ max, 3-letter uppercase currency),
  `closed_at_utc` being set exactly when the status is terminal, and status changes that go from one status to a different one.
- Indexes (see [Query performance](#query-performance)): `job_applications(owner_id, status | applied_on | created_at_utc)`,
  `job_applications(owner_id, COALESCE(updated_at_utc, created_at_utc), id)`, `job_applications(company_id, owner_id)`,
  trigram GIN on `upper(job_applications.job_title)` and `companies.normalized_name`,
  `interviews(job_application_id, scheduled_at_utc)`, partial `interviews(scheduled_at_utc) WHERE outcome = 'Pending'`,
  `status_changes(job_application_id, changed_at_utc)`, `application_notes(job_application_id, created_at_utc)`.
- The `pg_trgm` extension is enabled by the `AddQueryIndexes` migration.
- `job_applications` uses PostgreSQL's `xmin` system column as an optimistic concurrency token (no extra column).
- All `DateTime` values are stored as `timestamp with time zone` in UTC.

### Query performance

- Every query runs in PostgreSQL: filters, sorts, paging (`OFFSET`/`LIMIT` plus a `COUNT`) and dashboard aggregates.
  Lists project only the columns they return and are not tracked. The dashboard uses four aggregate queries plus the
  upcoming-interview page (a count and its rows); nothing is loaded just to be counted.
- Every application query is scoped to one owner, so its indexes lead with `owner_id`: `(owner_id, status)` for the status
  filter and per-status counts, `(owner_id, applied_on)` for date ranges and the `AppliedOn` sort, `(owner_id, created_at_utc)`
  for the `CreatedAt` sort, and an expression index on `(owner_id, COALESCE(updated_at_utc, created_at_utc), id)` for
  the default `Recent` sort, so a page is read in order without sorting.
- Searches are `upper(column) LIKE '%TERM%'` (with the term's wildcards escaped), which trigram GIN indexes on
  `upper(job_title)` and `companies.normalized_name` can serve; a plain B-tree index can't help a leading `%`.
- Upcoming interviews use the partial index on pending interviews' `scheduled_at_utc`.
- The two expression indexes aren't in the EF model; they're created with SQL in `AddQueryIndexes`.
  `QueryPlanTests` checks that EF Core's SQL matches each index and that PostgreSQL can answer the query from it.

### Migrations

```bash
dotnet ef migrations add <Name> --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API --output-dir Persistence/Migrations
dotnet ef database update     --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API
```

The integration test `Model_HasNoChangesMissingFromMigrations` fails if the model changes without a new migration.

`AddIdentityAndOwnership` deletes existing companies and applications: rows created before authentication have no owner.

## Installation

Requires the .NET 9 SDK and Docker.

```bash
docker compose up -d postgres              # PostgreSQL on localhost:5432 (local dev credentials)
dotnet tool restore                        # dotnet-ef
dotnet build
dotnet test                                # integration tests start their own PostgreSQL container
dotnet run --project src/JobTracker.API    # http://localhost:5037/swagger; applies pending migrations in Development
```

Or run everything in containers, without the .NET SDK:

```bash
docker compose up -d --build               # PostgreSQL + the API image on http://localhost:8080/swagger
```

Health checks: `GET /health/live` (process) and `GET /health/ready` (database reachable).

## Environment variables

In production every setting comes from environment variables. The production Compose file reads them from
`deploy/.env`: copy [`deploy/.env.example`](deploy/.env.example) and fill it in. The real file is git-ignored.

| Variable (`deploy/.env`) | Required | Default | Sets |
|--------------------------|----------|---------|------|
| `API_DOMAIN` | yes | | The public host name Caddy gets a certificate for |
| `POSTGRES_PASSWORD` | yes | | The database password (e.g. `openssl rand -hex 24`) |
| `POSTGRES_DB`, `POSTGRES_USER` | | `jobtracker` | The database name and user |
| `JWT_SIGNING_KEY` | yes | | `Jwt:SigningKey`, at least 32 bytes (e.g. `openssl rand -base64 48`). Changing it signs everyone out |
| `JWT_ISSUER`, `JWT_AUDIENCE` | | `JobTracker`, `JobTracker.API` | `Jwt:Issuer`, `Jwt:Audience` |
| `JWT_ACCESS_TOKEN_MINUTES` | | `15` | `Jwt:AccessTokenLifetimeMinutes` |
| `REFRESH_TOKEN_DAYS` | | `14` | `RefreshToken:LifetimeDays` |
| `OPENAPI_ENABLED` | | `true` | `OpenApi:Enabled`: public Swagger UI |
| `AUTH_REQUESTS_PER_MINUTE` | | `10` | `RateLimiting:AuthRequestsPerMinute` |
| `API_IMAGE` | | builds locally | Run a published image instead, e.g. `ghcr.io/tastai44/jobtracker-api:latest` |

The Compose file also sets `ConnectionStrings__JobTrackerDb` from the database variables, plus
`Database__MigrateOnStartup=true` and `ReverseProxy__Enabled=true`. Compose refuses to start if a required variable
is missing.

For local development, nothing needs setting: `appsettings.Development.json` holds a local connection string and a
development-only signing key.

### All settings

| Setting                          | Default            | Notes                                                                    |
|----------------------------------|--------------------|--------------------------------------------------------------------------|
| `Jwt:Issuer`                     | `JobTracker`       |                                                                          |
| `Jwt:Audience`                   | `JobTracker.API`   |                                                                          |
| `Jwt:SigningKey`                 | (dev only)         | At least 32 bytes. Checked at startup. `appsettings.Development.json` has a local-only key; elsewhere set `Jwt__SigningKey` or use user secrets. |
| `Jwt:AccessTokenLifetimeMinutes` | `15`               | 1–1440. Short, because browsers renew it with the refresh token          |
| `RefreshToken:LifetimeDays`      | `14`               | 1–365. Each refresh issues a new token, so this is the idle timeout      |
| `RefreshToken:ReuseGraceSeconds` | `10`               | 0–300. Window in which a just-rotated token fails without ending the session |
| `AuthCookie:Name`                | `jobtracker_refresh` | The refresh-token cookie                                               |
| `AuthCookie:SecurePolicy`        | `Always`           | `SameAsRequest` in Development, so the cookie works on http://localhost |
| `ConnectionStrings:JobTrackerDb` | (dev only)         | Npgsql connection string                                                  |
| `Database:MigrateOnStartup`      | `false`            | `true` in Development and in the Compose files                           |
| `OpenApi:Enabled`                | Development only   | Serves `/openapi/v1.json` and Swagger UI at `/swagger` (`/` redirects there) |
| `ReverseProxy:Enabled`           | `false`            | Trust `X-Forwarded-For`/`-Proto` from the proxy. Only when the API is reachable through the proxy alone |
| `RateLimiting:AuthRequestsPerMinute` | `10`           | Register + login per client IP; `0` turns it off                          |

Settings come from `appsettings*.json` and environment variables, which use `__` for `:` (e.g. `Jwt__SigningKey`).
Outside Development, responses get HSTS, and plain http is redirected to https.

## API documentation

- **Swagger UI** (try every endpoint in the browser): http://localhost:5037/swagger when running with `dotnet run`,
  http://localhost:8080/swagger with `docker compose up`, or `https://<API_DOMAIN>/swagger` when deployed. `/`
  redirects there.
- **OpenAPI document**: `/openapi/v1.json`, for generating clients or importing into other tools.
- **Postman collection**: [`postman/`](postman/), see [Postman collection](#postman-collection).
- **Sample requests** for the IDE: [`src/JobTracker.API/JobTracker.API.http`](src/JobTracker.API/JobTracker.API.http).

To call protected endpoints in Swagger UI, run `POST /api/auth/register` or `/api/auth/login`, copy `accessToken`,
and paste it into **Authorize**. Links to a single operation work too, e.g. `/swagger#/Dashboard/get_api_dashboard`.

### Endpoints

Browse and try every endpoint in Swagger UI at `/swagger` (in Development, and in deployments with `OpenApi:Enabled`). Enums are sent and returned as strings.
All routes except register and login need a bearer token, and only ever return or change the caller's own data.

| Method | Route                              | Description                                                                  |
|--------|------------------------------------|------------------------------------------------------------------------------|
| POST   | `/api/auth/register`               | Create an account; returns an access token (201)                             |
| POST   | `/api/auth/login`                  | Exchange email and password for an access token (401 when invalid or locked) |
| GET    | `/api/auth/me`                     | The user the token belongs to                                                |
| GET    | `/api/companies`                   | List, `?search=&industry=&sort=Name\|ApplicationCount\|Recent&descending=&page=&pageSize=` (max 100) |
| GET    | `/api/companies/{id}`              | Get one, with its application count                                          |
| POST   | `/api/companies`                   | Create                                                                       |
| PUT    | `/api/companies/{id}`              | Update                                                                       |
| DELETE | `/api/companies/{id}`              | Delete (409 while it has applications)                                       |
| GET    | `/api/applications`                | List; see [Filtering, sorting and paging](#filtering-sorting-and-paging)     |
| GET    | `/api/applications/{id}`           | Get one, with interviews, status history and allowed next statuses           |
| POST   | `/api/applications`                | Create (Wishlist, or Applied when `appliedOn` is set)                        |
| PUT    | `/api/applications/{id}`           | Replace details, salary and notes (open applications only)                   |
| PUT    | `/api/applications/{id}/notes`     | Set the free-text `notes` field only (also works on closed applications)     |
| POST   | `/api/applications/{id}/status`    | Change status following the workflow (409 if not allowed from the current one) |
| GET    | `/api/applications/{id}/status-history` | Every status change, oldest first                                       |
| DELETE | `/api/applications/{id}`           | Delete, with its interviews, notes and history                               |
| GET    | `/api/applications/{id}/interviews` | List, earliest first                                                        |
| GET    | `/api/applications/{id}/interviews/{interviewId}` | Get one                                                       |
| POST   | `/api/applications/{id}/interviews` | Schedule (Applied or Interviewing only; the first moves it to Interviewing)  |
| PUT    | `/api/applications/{id}/interviews/{interviewId}` | Replace type, time, location and notes of a pending interview |
| POST   | `/api/applications/{id}/interviews/{interviewId}/outcome` | Record Passed, Failed or Cancelled (once)             |
| DELETE | `/api/applications/{id}/interviews/{interviewId}` | Delete one entered by mistake (open applications only)        |
| GET    | `/api/applications/{id}/notes`     | Note log, newest first                                                       |
| GET    | `/api/applications/{id}/notes/{noteId}` | Get one                                                                 |
| POST   | `/api/applications/{id}/notes`     | Add a note `{ "content": "..." }` (also on closed applications)              |
| PUT    | `/api/applications/{id}/notes/{noteId}` | Edit a note                                                             |
| DELETE | `/api/applications/{id}/notes/{noteId}` | Delete a note                                                           |
| GET    | `/api/interviews`                  | Interviews across all applications, `?from=&to=&outcome=&type=&applicationId=&companyId=&descending=&page=&pageSize=` |
| GET    | `/api/interviews/upcoming`         | Pending interviews from now until `?days=` ahead (default 14, max 365), earliest first, paged |
| GET    | `/api/dashboard`                   | Statistics; `?months=` (1–24, default 6) and `?nextInterviews=` (0–20, default 5) |

Interview times are UTC; a time sent with an offset (e.g. `+11:00`) is converted, and one without an offset is taken as UTC.

### Authentication

Accounts are managed by ASP.NET Core Identity (users only, no roles); the API authenticates with JWT bearer tokens.

1. `POST /api/auth/register` or `POST /api/auth/login` with `{ "email": "...", "password": "..." }`.
2. Send the returned `accessToken` as `Authorization: Bearer <token>`. In Swagger UI, use **Authorize**.
3. When it expires, `POST /api/auth/refresh` (browser apps; see below) or log in again.

- Every endpoint requires a valid token (a fallback authorization policy), except register, login, refresh, logout, the health checks and the OpenAPI document.
- Passwords need at least 8 characters, with a digit, a lowercase and an uppercase letter.
- After 5 failed logins in a row an account is locked for 5 minutes. Login failures all return the same 401 message,
  so responses don't reveal which emails are registered.
- Register and login are rate limited per client IP (10 a minute by default); over the limit they return 429 with
  `Retry-After`. Lockout protects one account; the rate limit protects the server from attempts across many.
- Access tokens are HMAC-SHA256 signed, valid for 15 minutes (`Jwt:AccessTokenLifetimeMinutes`), and carry the user id in `sub`.

#### Refresh tokens (browser sessions)

Register and login also set a refresh token in a cookie: `jobtracker_refresh`, **HttpOnly**, **Secure**,
**SameSite=Strict**, `Path=/api/auth`, valid for 14 days. A browser app keeps the access token in memory only (never
in `localStorage`) and gets a new one from the cookie, after a page reload or when it expires:

| Endpoint | Does |
|----------|------|
| `POST /api/auth/refresh` | Needs the cookie and an `X-Requested-With` header (any value). Returns a new `AuthResponse` and replaces the cookie. 401 (and clears the cookie) when the session is over. |
| `POST /api/auth/logout` | Revokes the session and clears the cookie. 204, also without a cookie. |

- **Rotation.** Each refresh token works once; refreshing replaces it. Tokens from one sign-in form a family.
- **Reuse detection.** A token presented again after it was rotated means someone holds a copy, so the whole family is
  revoked and every holder must sign in again. Within 10 seconds of rotation (`RefreshToken:ReuseGraceSeconds`) a reused
  token just fails, so two tabs refreshing at once don't sign the user out. Of concurrent refreshes with one token,
  exactly one succeeds.
- **Storage.** The `refresh_tokens` table holds a SHA-256 hash of each token, never the token. Tokens are 256 random
  bits. Deleting a user deletes their tokens; a user's long-expired tokens are removed when they sign in.
- **CSRF.** SameSite=Strict keeps the cookie off cross-site requests, and `refresh` also needs the custom header,
  which a cross-site page can't send without a CORS preflight (the API allows none). The data API never reads the cookie:
  it only accepts the bearer token, so it isn't exposed to CSRF at all.
- **Limits.** Logout ends the refresh session; an access token already issued stays valid until it expires (at most 15
  minutes). Changing `Jwt:SigningKey` invalidates access tokens but not refresh tokens.
- The cookie only works when the browser app and the API share a site (e.g. the app served through the same Caddy host,
  or a dev-server proxy). Non-browser clients can ignore it.

### Data isolation

Each user only ever sees their own companies and applications:

- `ICurrentUser` (Application) exposes the id from the token's `sub` claim; the API implements it from `HttpContext`.
- `ApplicationDbContext` applies a global query filter on `Company` and `JobApplication` (`OwnerId == current user`), so
  every query, count, update and bulk delete is scoped to the current user. Without a user it matches nothing.
  Interviews and status changes are only reached through their job application.
- Services set the owner when creating companies and applications.
- Another user's company or application returns **404**, never 403, so ids can't be probed. Company names are unique per user.
- The database backs this up: the composite foreign key stops an application from referencing another user's company.

### Filtering, sorting and paging

Lists return `{ items, page, pageSize, totalCount, totalPages, hasNextPage, hasPreviousPage }`. `page` starts at 1;
`pageSize` defaults to 20, max 100. Every sort ends with the id, so the order is total and pages never repeat or skip rows.

`GET /api/applications` parameters (all optional, combined with AND):

| Parameter        | Meaning                                                                                  |
|------------------|------------------------------------------------------------------------------------------|
| `status`         | Any of these statuses; repeat for several: `?status=Applied&status=Interviewing`          |
| `companyId`      | One company                                                                              |
| `workMode`, `employmentType` | Exact match                                                                  |
| `appliedFrom`, `appliedTo` | Applied-date range, inclusive (`yyyy-MM-dd`). Excludes applications not yet applied for |
| `openOnly`       | `true` to leave out closed applications                                                  |
| `search`         | Case-insensitive "contains" on job title or company name. `%` and `_` match literally     |
| `sort`           | `Recent` (default; last created or updated), `AppliedOn`, `Company`, `JobTitle`, `CreatedAt` |
| `descending`     | Default `true`                                                                           |

`GET /api/interviews` takes `from` (inclusive) and `to` (exclusive) as UTC times, and `outcome` and `type` like
`status` above. `GET /api/companies` searches the name (`search`) and industry (`industry`) the same way.

### Dashboard

`GET /api/dashboard` returns, for the caller's data only (dates in UTC):

| Field            | Contents                                                                                       |
|------------------|------------------------------------------------------------------------------------------------|
| `totals`         | Applications in total, open and closed, and applied for in the last 7 and 30 days                |
| `byStatus`       | Count per status, in workflow order, including zeros                                           |
| `conversion`     | Of the applications ever applied for: how many got a response (interviewing, offer or rejection), reached an interview, an offer, or were accepted; with rates from 0 to 1 (null before anything is applied for) |
| `interviews`     | Counts by outcome, overdue (pending but in the past) and upcoming in the next 7 days            |
| `appliedByMonth` | Applications per applied month, oldest first, ending with the current month                     |
| `nextInterviews` | The soonest pending interviews in the next 30 days, with job title and company                   |

### Errors

Errors are returned as RFC 7807 problem details:

| Status | When                                                                              |
|--------|-----------------------------------------------------------------------------------|
| 400    | FluentValidation failure (field errors keyed by camelCase JSON path) or malformed JSON |
| 401    | Missing, invalid or expired token; wrong email or password                        |
| 404    | Unknown id or route, or an id that belongs to another user (including interviews and notes) |
| 405    | HTTP method not supported by the route (the `Allow` header lists those that are)   |
| 409    | Conflict with the current state: duplicate company name or email; deleting a company that has applications; a status transition not allowed from the current status (the message lists the allowed ones); editing a closed application or a finished interview; scheduling in a Wishlist/Offer/closed application; two interviews at the same time; or another request changed the application first |
| 415    | Request body is not `application/json`                                            |
| 422    | Domain rule violated by the input itself, e.g. an interview before the applied date |
| 429    | Too many register or login requests from one IP (`Retry-After` says when to retry) |

### Business conflicts and concurrency

The domain throws `BusinessConflictException` (a `DomainException`) when a request is valid on its own but not in the
application's current state; the API returns **409**. Other domain rule violations return **422**.

Requests that change an application load it, apply the change through the aggregate, then save. The save is checked
against the version that was loaded (PostgreSQL `xmin`), and every change, including to interviews and notes, updates
the application row. If another request changed the application in between, nothing is saved and the API returns
**409**, so two concurrent status changes can't both be recorded from the same starting status. Reload and retry.

## Postman collection

[`postman/JobTracker.postman_collection.json`](postman/JobTracker.postman_collection.json) has a request for every
endpoint, with example bodies, descriptions and tests, in an order that runs end to end: health, register and log in,
companies, applications and status changes, interviews, notes, the dashboard, one request per error response, and clean-up.
Each run registers a new user, and scripts pass ids between requests through collection variables.

1. Start the API: `dotnet run --project src/JobTracker.API` (http://localhost:5037).
2. In Postman, import the collection and `postman/JobTracker.local.postman_environment.json`, pick the **JobTracker local**
   environment and *Run collection*. Or from the command line:

   ```bash
   npx newman run postman/JobTracker.postman_collection.json -e postman/JobTracker.local.postman_environment.json
   ```

To call endpoints one by one, run *Register* or *Login* first: they store the access token that the collection sends as
a bearer token.

## Testing

```bash
dotnet test                                              # everything (integration tests need Docker)
dotnet test tests/JobTracker.Domain.Tests                # no dependencies
dotnet test tests/JobTracker.Application.Tests           # no dependencies (SQLite in memory)
dotnet test tests/JobTracker.API.IntegrationTests        # starts PostgreSQL 17 with Testcontainers
```

| Project | What it covers | How |
|---------|----------------|-----|
| `JobTracker.Domain.Tests` | Entity rules: creation, every from → to status pair against the documented workflow, interviews (scheduling, clashes, outcomes), notes, salary range | Plain unit tests |
| `JobTracker.Application.Tests` | Validators; every service: ownership (another user's data is not found), not-found, validation and conflict errors, filters, sorting, paging, dashboard figures and date windows | Services run against SQLite in memory through a test `DbContext` with the same query filters and aggregate mapping; the clock is a `FakeTimeProvider`, so dates are fixed |
| `JobTracker.API.IntegrationTests` | Every endpoint over HTTP against real PostgreSQL with the real migrations: authentication (register, login, lockout, rejected tokens), authorization, the error contract, ownership, concurrency, query plans | `WebApplicationFactory` + Testcontainers |

Authentication and authorization tests:

- `AuthorizationCoverageTests` finds every endpoint the app maps and calls each without a token: all must return 401 except
  register, login and the health checks, and the set of anonymous endpoints must be exactly those four. New endpoints are
  covered automatically.
- `AuthEndpointsTests` rejects tokens that are malformed, unsigned (`alg: none`), signed with another key, expired, for
  another issuer or audience, or without a valid user id (`sub`).
- `OwnershipEndpointsTests` and the service tests check that another user's data is reported as not found.

Error responses (`ErrorResponseTests`): each status (400 validation, 400 malformed JSON, 401, 404, 405, 409, 415, 422)
returns `application/problem+json` with a matching `status`, a `title` and a `traceId`, and no exception details.

## Deployment

The production stack ([`deploy/docker-compose.prod.yml`](deploy/docker-compose.prod.yml)) runs three containers on
one Docker host (see the [deployment diagram](#architecture)):

- **caddy**: the only container with published ports (80, 443). It gets and renews a Let's Encrypt certificate for
  `API_DOMAIN`, redirects http to https, adds security headers and proxies to the API.
- **api**: the image from the [`Dockerfile`](Dockerfile): Alpine, non-root, port 8080, with a health check. It applies
  migrations on startup, trusts the proxy's forwarded headers, and serves Swagger UI.
- **postgres**: PostgreSQL 17 with its data in the `pgdata` volume.

### Deploy to a server

Any Linux VM with Docker works (e.g. a small DigitalOcean droplet, Hetzner Cloud, AWS Lightsail or EC2).

1. Point a DNS `A` record for your domain (e.g. `jobtracker-api.example.com`) at the server, and open ports 80 and 443.
2. On the server:

   ```bash
   git clone <this repository> jobtracker && cd jobtracker
   cp deploy/.env.example deploy/.env
   # Edit deploy/.env: API_DOMAIN, plus generated secrets:
   #   POSTGRES_PASSWORD=$(openssl rand -hex 24)
   #   JWT_SIGNING_KEY=$(openssl rand -base64 48)
   docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
   ```

3. Check it: `curl https://<API_DOMAIN>/health/ready` returns `Healthy`; Swagger UI is at `https://<API_DOMAIN>/`.
   Run the Postman collection against it with `--env-var baseUrl=https://<API_DOMAIN>`.

To try the stack locally first, set `API_DOMAIN=localhost`: Caddy then uses its own local certificate authority (use
`curl -k`).

**Updating**: `git pull`, then the same `up -d --build`. Pending migrations are applied when the new API container
starts. To run the image CI publishes instead of building on the server, set `API_IMAGE=ghcr.io/<owner>/jobtracker-api:latest`
in `deploy/.env` and run `docker compose ... pull api && docker compose ... up -d`.

**Secrets** live only in `deploy/.env` on the server (git-ignored). Compose refuses to start without
`POSTGRES_PASSWORD`, `JWT_SIGNING_KEY` and `API_DOMAIN`, and the API refuses a signing key shorter than 32 bytes.

**Backups**: `docker compose -f deploy/docker-compose.prod.yml exec postgres pg_dump -U jobtracker jobtracker > backup.sql`.

### Free hosting: Render + Neon + Vercel

A no-cost alternative to a server, for a personal or portfolio deployment:

```
browser ──> Vercel (frontend, https://<app>.vercel.app)
              └─ /api/*, /health/*  rewritten to ──> Render (this API, Docker) ──> Neon (PostgreSQL)
```

The browser only ever talks to the Vercel domain, so the refresh-token cookie (`SameSite=Strict`, path `/api/auth`)
works and the API needs no CORS policy. The rewrite is in the frontend repository's `vercel.json`.

1. **Neon** (database). Create a project in **AWS Asia Pacific (Singapore)**. From *Connect*, take the **direct**
   connection (host without `-pooler`) and write it in Npgsql format:

   ```
   Host=ep-xxxx.ap-southeast-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=<password>;SSL Mode=VerifyFull
   ```

   Npgsql doesn't accept the `postgresql://` URL Neon shows. If the connection fails with a certificate error, use
   `SSL Mode=Require` (still encrypted, without certificate checks).
2. **Render** (API). *New > Blueprint*, connect this repository; [`render.yaml`](render.yaml) defines the service.
   Paste the Neon string when asked for `ConnectionStrings__JobTrackerDb`. The first deploy builds the image and applies
   the migrations. Check `https://<service>.onrender.com/health/ready` returns `Healthy`. Render adds a suffix when the
   name is taken (this deployment is `jobtracker-api-87yd`), so **always copy the URL from the service page** into the
   frontend's `vercel.json`: a guessed URL can belong to someone else's app, which would then receive your users'
   requests, passwords included.
3. **Vercel** (frontend). Import the frontend repository; `vercel.json` sets the build. Leave `VITE_API_BASE_URL`
   unset, so the app calls `/api` on its own origin.

**Limits of the free plans** (check each provider's pricing page; they change):

- Render spins the API down after 15 minutes without requests; the next request waits about a minute while it starts.
  To keep it awake, ping `/health/live` every 10–14 minutes from a free cron service (e.g. cron-job.org). That
  endpoint doesn't touch the database, so Neon can still scale to zero.
- Neon's free plan has a monthly compute allowance and storage cap, and scales to zero when idle (the first query after
  that takes a moment; the API retries transient failures).
- Behind Vercel, the API sees Vercel's address rather than each user's, so the sign-in rate limit
  (`RateLimiting__AuthRequestsPerMinute`) is shared by everyone using the site. Fine for personal use; raise it if
  several people sign in at once.
- Render redeploys on every push to `main`. To deploy only after CI passes, change *Auto-Deploy* to *After CI checks
  pass* in the service settings.
- **Backups**: Neon keeps a short restore history on the free plan; for your own copy run
  `pg_dump "<neon postgresql:// URL>" > backup.sql`.

### Continuous integration

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) builds and runs all tests (Testcontainers uses the runner's
Docker) on every push and pull request. On `main`, it then publishes the API image to GitHub Container Registry as
`ghcr.io/<owner>/jobtracker-api:latest` and `:sha-<commit>`.

## Screenshots

Swagger UI, captured from the API running in Docker with demo data (fictional companies).

**All endpoints, grouped by resource.** Closed padlocks mean the bearer token is set.

![Swagger UI endpoint overview](docs/images/swagger-overview.png)

**Signing in.** The token from register or login goes into *Authorize*.

![Swagger UI Authorize dialog](docs/images/swagger-authorize.png)

**Dashboard statistics**: `GET /api/dashboard`.

![Dashboard response in Swagger UI](docs/images/swagger-dashboard.png)

<details>
<summary><b>Creating an application</b>: <code>POST /api/applications</code>, 201 with the new application</summary>

![Creating an application in Swagger UI](docs/images/swagger-create-application.png)

</details>

<details>
<summary><b>Filtering and paging</b>: <code>GET /api/applications?openOnly=true&amp;sort=AppliedOn&amp;pageSize=3</code></summary>

![Filtered, paged list of applications in Swagger UI](docs/images/swagger-list-applications.png)

</details>

<details>
<summary><b>A validation error</b>: 400 problem details with an error per field</summary>

![Validation error response in Swagger UI](docs/images/swagger-validation-error.png)

</details>
