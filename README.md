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

## Getting started

```bash
dotnet build
dotnet test
dotnet run --project src/JobTracker.API
```
