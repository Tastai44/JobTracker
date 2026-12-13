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

- **JobApplication** (aggregate root): company, job title, URL, location, work mode, employment type,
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

- Company and job title are required (max 200 characters); the job URL must be an absolute http/https URL.
- Only the transitions above are allowed. Accepted, Declined, Rejected and Withdrawn are terminal (closed).
- Every transition is recorded in the status history.
- Interviews can only be scheduled while Applied or Interviewing. Scheduling the first one moves the application to Interviewing.
- Interviews cannot be scheduled before the applied date.
- An interview's outcome can be recorded once; after that it can't be rescheduled.
- Closing an application cancels its pending interviews.
- Closed applications can't be edited, except for notes.

## Database

PostgreSQL 17 via EF Core (Npgsql) with snake_case naming. Schema lives in
`src/JobTracker.Infrastructure/Persistence` (`ApplicationDbContext`, one `IEntityTypeConfiguration` per entity, `Migrations/`).

| Table              | Notes                                                                                   |
|--------------------|-----------------------------------------------------------------------------------------|
| `job_applications` | Aggregate root. `SalaryRange` is an owned type (`salary_min`, `salary_max`, `salary_currency`). |
| `interviews`       | FK `job_application_id` → `job_applications`, cascade delete.                            |
| `status_changes`   | FK `job_application_id` → `job_applications`, cascade delete.                            |

- Enums are stored as strings, each limited to known values by a check constraint.
- Check constraints also cover the salary range (non-negative, min ≤ max, 3-letter uppercase currency),
  `closed_at_utc` being set exactly when the status is terminal, and status changes that go from one status to a different one.
- Indexes: `job_applications(status | applied_on | created_at_utc | company)`,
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

### Migrations

```bash
dotnet ef migrations add <Name> --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API --output-dir Persistence/Migrations
dotnet ef database update     --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API
```

The integration test `Model_HasNoChangesMissingFromMigrations` fails if the model changes without a new migration.
