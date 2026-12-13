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
```

## Domain model

- **Company**: name (unique, case-insensitive), website, industry, location and notes.
- **JobApplication** (aggregate root): company (by id), job title, URL, location, work mode, employment type,
  salary range, notes, status, applied date, interviews and status history.
- **Interview**: type, scheduled time, location, notes and outcome. Managed only through its `JobApplication`.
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
- Every transition is recorded in the status history.
- Interviews can only be scheduled while Applied or Interviewing. Scheduling the first one moves the application to Interviewing.
- Interviews cannot be scheduled before the applied date.
- An interview's outcome can be recorded once; after that it can't be rescheduled.
- Closing an application cancels its pending interviews.
- Closed applications can't be edited, except for notes.
- A company can't be deleted while it still has applications.

## Database

PostgreSQL 17 via EF Core (Npgsql) with snake_case naming. Schema lives in
`src/JobTracker.Infrastructure/Persistence` (`ApplicationDbContext`, one `IEntityTypeConfiguration` per entity, `Migrations/`).

| Table              | Notes                                                                                   |
|--------------------|-----------------------------------------------------------------------------------------|
| `companies`        | Unique index on `normalized_name` (upper-cased name).                                    |
| `job_applications` | Aggregate root. FK `company_id` → `companies`, restrict delete. `SalaryRange` is an owned type (`salary_min`, `salary_max`, `salary_currency`). |
| `interviews`       | FK `job_application_id` → `job_applications`, cascade delete.                            |
| `status_changes`   | FK `job_application_id` → `job_applications`, cascade delete.                            |

- Enums are stored as strings, each limited to known values by a check constraint.
- Check constraints also cover the salary range (non-negative, min ≤ max, 3-letter uppercase currency),
  `closed_at_utc` being set exactly when the status is terminal, and status changes that go from one status to a different one.
- Indexes: `job_applications(status | applied_on | created_at_utc | company_id)`,
  `interviews(job_application_id, scheduled_at_utc)`, partial `interviews(scheduled_at_utc) WHERE outcome = 'Pending'`,
  `status_changes(job_application_id, changed_at_utc)`.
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

## API

Browse and try every endpoint in Swagger UI at `/swagger` (Development only). Enums are sent and returned as strings.

| Method | Route                              | Description                                                                  |
|--------|------------------------------------|------------------------------------------------------------------------------|
| GET    | `/api/companies`                   | List, `?search=&page=&pageSize=` (max 100), sorted by name                    |
| GET    | `/api/companies/{id}`              | Get one, with its application count                                          |
| POST   | `/api/companies`                   | Create                                                                       |
| PUT    | `/api/companies/{id}`              | Update                                                                       |
| DELETE | `/api/companies/{id}`              | Delete (409 while it has applications)                                       |
| GET    | `/api/applications`                | List, `?status=&companyId=&search=&openOnly=&sort=Recent\|AppliedOn\|Company\|JobTitle&descending=&page=&pageSize=` |
| GET    | `/api/applications/{id}`           | Get one, with interviews, status history and allowed next statuses           |
| POST   | `/api/applications`                | Create (Wishlist, or Applied when `appliedOn` is set)                        |
| PUT    | `/api/applications/{id}`           | Replace details, salary and notes (open applications only)                   |
| PUT    | `/api/applications/{id}/notes`     | Update notes only (also works on closed applications)                        |
| POST   | `/api/applications/{id}/status`    | Change status following the workflow                                         |
| DELETE | `/api/applications/{id}`           | Delete, with its interviews and history                                      |

Errors are returned as RFC 7807 problem details:

| Status | When                                                                              |
|--------|-----------------------------------------------------------------------------------|
| 400    | FluentValidation failure (field errors keyed by camelCase JSON path) or malformed JSON |
| 404    | Unknown id                                                                        |
| 409    | Duplicate company name, or deleting a company that has applications              |
| 422    | Domain rule violated, e.g. an invalid status transition or editing a closed application |

### Migrations

```bash
dotnet ef migrations add <Name> --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API --output-dir Persistence/Migrations
dotnet ef database update     --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API
```

The integration test `Model_HasNoChangesMissingFromMigrations` fails if the model changes without a new migration.
