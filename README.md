# JobTracker

A job application tracker built with ASP.NET Core (.NET 9) following Clean Architecture.

## Solution structure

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

PostgreSQL 17 via EF Core (Npgsql) with snake_case naming. Schema lives in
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

## Getting started

Requires the .NET 9 SDK and Docker.

```bash
docker compose up -d                       # PostgreSQL on localhost:5432 (local dev credentials)
dotnet tool restore                        # dotnet-ef
dotnet build
dotnet test                                # integration tests start their own PostgreSQL container
dotnet run --project src/JobTracker.API    # applies pending migrations on startup in Development
```

Health checks: `GET /health/live` (process) and `GET /health/ready` (database reachable).

## Authentication

Accounts are managed by ASP.NET Core Identity (users only, no roles); the API authenticates with JWT bearer tokens.

1. `POST /api/auth/register` or `POST /api/auth/login` with `{ "email": "...", "password": "..." }`.
2. Send the returned `accessToken` as `Authorization: Bearer <token>`. In Swagger UI, use **Authorize**.

- Every endpoint requires a valid token (a fallback authorization policy), except register, login, the health checks and the OpenAPI document.
- Passwords need at least 8 characters, with a digit, a lowercase and an uppercase letter.
- After 5 failed logins in a row an account is locked for 5 minutes. Login failures all return the same 401 message,
  so responses don't reveal which emails are registered.
- Tokens are HMAC-SHA256 signed, valid for 60 minutes (`Jwt:AccessTokenLifetimeMinutes`), and carry the user id in `sub`.
  There are no refresh tokens yet: log in again when a token expires.

### Data isolation

Each user only ever sees their own companies and applications:

- `ICurrentUser` (Application) exposes the id from the token's `sub` claim; the API implements it from `HttpContext`.
- `ApplicationDbContext` applies a global query filter on `Company` and `JobApplication` (`OwnerId == current user`), so
  every query, count, update and bulk delete is scoped to the current user. Without a user it matches nothing.
  Interviews and status changes are only reached through their job application.
- Services set the owner when creating companies and applications.
- Another user's company or application returns **404**, never 403, so ids can't be probed. Company names are unique per user.
- The database backs this up: the composite foreign key stops an application from referencing another user's company.

### Configuration

| Setting                          | Default            | Notes                                                                    |
|----------------------------------|--------------------|--------------------------------------------------------------------------|
| `Jwt:Issuer`                     | `JobTracker`       |                                                                          |
| `Jwt:Audience`                   | `JobTracker.API`   |                                                                          |
| `Jwt:SigningKey`                 | (dev only)         | At least 32 bytes. Checked at startup. `appsettings.Development.json` has a local-only key; elsewhere set `Jwt__SigningKey` or use user secrets. |
| `Jwt:AccessTokenLifetimeMinutes` | `60`               | 1–1440                                                                    |

## API

Browse and try every endpoint in Swagger UI at `/swagger` (Development only). Enums are sent and returned as strings.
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

### Business conflicts and concurrency

The domain throws `BusinessConflictException` (a `DomainException`) when a request is valid on its own but not in the
application's current state; the API returns **409**. Other domain rule violations return **422**.

Requests that change an application load it, apply the change through the aggregate, then save. The save is checked
against the version that was loaded (PostgreSQL `xmin`), and every change, including to interviews and notes, updates
the application row. If another request changed the application in between, nothing is saved and the API returns
**409**, so two concurrent status changes can't both be recorded from the same starting status. Reload and retry.

### Migrations

```bash
dotnet ef migrations add <Name> --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API --output-dir Persistence/Migrations
dotnet ef database update     --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API
```

The integration test `Model_HasNoChangesMissingFromMigrations` fails if the model changes without a new migration.

`AddIdentityAndOwnership` deletes existing companies and applications: rows created before authentication have no owner.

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

## Postman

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
