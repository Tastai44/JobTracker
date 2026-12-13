# Part 2: Domain layer, infrastructure and database (Phases 3–4)

[Index](README.md) · [Part 1](01-planning-setup.md) · **Part 2** · [Part 3](03-auth-application-api.md) · [Part 4](04-features.md) · [Part 5](05-validation-testing.md) · [Part 6](06-deployment-docs.md)

---

## Phase 3: Domain layer

The domain holds the business rules and has no framework dependencies. Entities protect their own state: private
setters, factory methods, and methods named after business actions (`ChangeStatus`, not `set Status`).

#### [x] DOM-001: Base entity

- **Description:** Shared identity and audit timestamps for every entity.
- **Steps:**
  1. `abstract class BaseEntity` with `Guid Id { get; protected init; } = Guid.NewGuid()`.
  2. `DateTime CreatedAtUtc` and `DateTime? UpdatedAtUtc`, with a protected `Touch()` that sets `UpdatedAtUtc`.
  3. Client-generated `Guid` ids (no database round trip to get an id; use `Guid.CreateVersion7()` on .NET 9+ for
     index-friendly ordering if you like).
- **Where:** `Domain/Common/BaseEntity.cs`.
- **Depends on:** SOL-001.
- **Acceptance criteria:** every entity derives from it; ids are set before saving.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-002: Enums

- **Description:** Closed sets of values used by the entities.
- **Steps:** `ApplicationStatus`, `WorkMode`, `EmploymentType`, `InterviewType`, `InterviewOutcome`, with explicit
  numeric values (stable if reordered) and an `Unspecified = 0` where "not given" is meaningful.
- **Where:** `Domain/Enums/`.
- **Depends on:** PLAN-002.
- **Acceptance criteria:** stored as strings (DB-004) and serialised as strings (API-002).
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-003: Domain exceptions and guard clauses

- **Description:** One exception type for broken business rules, with a subtype for "valid input, wrong state", so the
  API can map them to 422 and 409.
- **Steps:**
  1. `DomainException : Exception` for rule violations (→ 422).
  2. `BusinessConflictException : DomainException` for state conflicts (→ 409).
  3. `Guard` helpers (`AgainstNullOrWhiteSpace`, `AgainstTooLong`, `AgainstInvalidUrl`) that throw `DomainException`.
- **Where:** `Domain/Common/DomainException.cs`, `BusinessConflictException.cs`, `Guard.cs`.
- **Depends on:** DOM-001.
- **Acceptance criteria:** entities throw only these; the exception handler (VAL-003) maps them.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-004: `Company` entity

- **Description:** An employer, owned by one user.
- **Steps:**
  1. Properties: `OwnerId`, `Name` (required, ≤ 200), `NormalizedName` (trimmed, upper-case, for uniqueness), `Website`
     (absolute http/https URL), `Industry`, `Location`, `Notes`.
  2. `static Create(ownerId, name, …)` and `Update(…)`, both validating with `Guard`.
- **Where:** `Domain/Entities/Company.cs`.
- **Depends on:** DOM-001, DOM-003.
- **Acceptance criteria:** an invalid company can't be constructed (unit tests, TEST-001).
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-005: `SalaryRange` value object

- **Description:** Optional min/max salary with a currency, validated as a unit.
- **Steps:** immutable `record`/class with `Min`, `Max`, `Currency` (3-letter ISO 4217); rules: non-negative,
  min ≤ max, currency required when an amount is set.
- **Where:** `Domain/ValueObjects/SalaryRange.cs`.
- **Depends on:** DOM-003.
- **Acceptance criteria:** invalid ranges throw; equality is by value.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-006: `JobApplication` aggregate root

- **Description:** The central entity; owns its interviews, notes and status history. All changes to children go
  through it, so its rules are always enforced.
- **Steps:**
  1. Properties: `OwnerId`, `CompanyId`, `JobTitle`, `JobUrl`, `Location`, `WorkMode`, `EmploymentType`, `Salary`,
     `Notes`, `Status`, `AppliedOn`, `ClosedAtUtc`.
  2. Private backing lists for `Interviews`, `StatusHistory`, `NoteLog`, exposed as `IReadOnlyCollection`.
  3. `static Create(…)`: starts in Wishlist, or Applied when an applied date is given (records both changes).
  4. `UpdateDetails`, `SetSalary`, `UpdateNotes`: refuse when closed (except notes).
- **Where:** `Domain/Entities/JobApplication.cs`.
- **Depends on:** DOM-002, DOM-005.
- **Acceptance criteria:** no public setters; children can't be added without the aggregate.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-007: Status transitions with validation

- **Description:** Only allowed transitions succeed; invalid ones throw a conflict listing the allowed statuses.
- **Steps:**
  1. A static transition table (`Dictionary<ApplicationStatus, ApplicationStatus[]>`).
  2. `CanTransition(from, to)`, `IsTerminal(status)`, `AllowedNextStatuses`.
  3. `ChangeStatus(newStatus, note)`: validate, record a `StatusChange`, set `ClosedAtUtc` when terminal, cancel pending
     interviews when closing.
  4. `MarkAsApplied(appliedOn)` for Wishlist → Applied with a date (not in the future).
- **Where:** `Domain/Entities/JobApplication.cs`.
- **Depends on:** DOM-006, PLAN-002.
- **Acceptance criteria:** every from→to pair behaves as in the README table (TEST-002 checks all 64 pairs).
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-008: `StatusChange` history entry

- **Description:** An audit record of each transition.
- **Steps:** `JobApplicationId`, `FromStatus` (null for the first), `ToStatus`, `Note`, `ChangedAtUtc`; created only by
  the aggregate.
- **Where:** `Domain/Entities/StatusChange.cs`.
- **Depends on:** DOM-006.
- **Acceptance criteria:** every successful transition adds exactly one entry; rejected transitions add none.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-009: `Interview` entity and its rules

- **Description:** Interviews of an application, with scheduling rules.
- **Steps:**
  1. `Type`, `ScheduledAtUtc`, `Location`, `Notes`, `Outcome` (Pending, Passed, Failed, Cancelled).
  2. On the aggregate: `ScheduleInterview` (only while Applied/Interviewing; not before the applied date; no two
     pending interviews in the same minute; the first one moves Applied → Interviewing), `RescheduleInterview`,
     `UpdateInterview` (pending only), `RecordInterviewOutcome` (once), `RemoveInterview` (open applications only).
- **Where:** `Domain/Entities/Interview.cs`, `JobApplication.cs`.
- **Depends on:** DOM-006, DOM-007.
- **Acceptance criteria:** each rule has a passing unit test.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DOM-010: `ApplicationNote` entity

- **Description:** Timestamped entries in an application's note log (separate from the single `Notes` field).
- **Steps:** `Content` (required, ≤ 4000), `CreatedAtUtc`, `UpdatedAtUtc`; `AddNote`, `EditNote`, `RemoveNote` on the
  aggregate, allowed on closed applications too.
- **Where:** `Domain/Entities/ApplicationNote.cs`, `JobApplication.cs`.
- **Depends on:** DOM-006.
- **Acceptance criteria:** blank notes are rejected; editing sets `UpdatedAtUtc`.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] DOM-011: Inject time into the domain

- **Description:** Entities currently read `DateTime.UtcNow` directly (in `BaseEntity` and the rules "applied date not
  in the future" and "interview not before applied date"), so tests can't fix the date. Services already use
  `TimeProvider`.
- **Steps:**
  1. Pass `DateTime utcNow` (or `TimeProvider`) into the methods that need the current time: `Create`, `ChangeStatus`,
     `MarkAsApplied`, `ScheduleInterview`.
  2. Services pass `timeProvider.GetUtcNow().UtcDateTime`.
  3. Remove `DateTime.UtcNow` from the Domain project.
- **Where:** `Domain/Common/BaseEntity.cs`, `Domain/Entities/*.cs`, `Application/*/…Service.cs`.
- **Depends on:** DOM-006.
- **Acceptance criteria:** `grep DateTime.UtcNow src/JobTracker.Domain` finds nothing; domain tests set times
  explicitly.
- **Priority:** Low · **Difficulty:** Medium · **Scope:** Optional
- **In this repo:** partly: services and their tests use `TimeProvider`/`FakeTimeProvider`; entities don't.

#### [ ] DOM-012: Add Screening and Assessment as statuses

- **Description:** Your brief lists Screening, Interview and Assessment as statuses. This repo models them as
  Interviewing plus interview types. Add them only if you want the pipeline stage itself visible (e.g. in dashboard
  counts).
- **Steps:**
  1. Add `Screening` and `Assessment` to `ApplicationStatus` (new numeric values; don't renumber).
  2. Update the transition table (e.g. Applied → Screening → Interviewing → Assessment → Offer; each can go to
     Rejected/Withdrawn) and decide which interview types trigger which status.
  3. Update the enum check constraint with a migration (DB-004), the README table, the dashboard funnel, the Postman
     collection and TEST-002's expected table.
- **Where:** `Domain/Enums/ApplicationStatus.cs`, `Domain/Entities/JobApplication.cs`, a new migration, docs.
- **Depends on:** DOM-007, DB-007.
- **Acceptance criteria:** the transition-matrix test passes with the new table; existing data still loads.
- **Priority:** Low · **Difficulty:** Medium · **Scope:** Optional
- **In this repo:** not started (design decision recorded in PLAN-002).

---

## Phase 4: Infrastructure and database

#### [x] DB-001: Add EF Core with Npgsql and the `DbContext`

- **Description:** The persistence layer.
- **Steps:**
  1. Infrastructure: `Npgsql.EntityFrameworkCore.PostgreSQL`, `EFCore.NamingConventions`; API:
     `Microsoft.EntityFrameworkCore.Design` (private assets).
  2. `ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>, IApplicationDbContext`.
  3. Register with `AddDbContext` using `GetConnectionString("JobTrackerDb")`; fail fast if missing.
  4. `ApplyConfigurationsFromAssembly`.
- **Where:** `Infrastructure/Persistence/ApplicationDbContext.cs`, `Infrastructure/DependencyInjection.cs`.
- **Depends on:** SOL-002, ENV-003.
- **Acceptance criteria:** the API starts and connects (`/health/ready` → Healthy).
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DB-002: Connection string and secrets handling

- **Description:** No real credentials in source control.
- **Steps:**
  1. Dev connection string (local Docker DB only) in `appsettings.Development.json`.
  2. Elsewhere: environment variable `ConnectionStrings__JobTrackerDb`, or `dotnet user-secrets` locally.
  3. Production values only in `deploy/.env` on the server (git-ignored).
- **Where:** `API/appsettings*.json`, `deploy/.env.example`.
- **Depends on:** DB-001.
- **Acceptance criteria:** `git grep -i password` finds only dev/test placeholders.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DB-003: snake_case naming and UTC timestamps

- **Description:** PostgreSQL-friendly names; consistent time handling.
- **Steps:**
  1. `.UseSnakeCaseNamingConvention()`.
  2. Store `DateTime` as `timestamp with time zone`, always UTC (a converter that enforces `DateTimeKind.Utc`).
  3. `DateOnly` for applied dates (`date`).
- **Where:** `Infrastructure/DependencyInjection.cs`, `Persistence/Converters/UtcDateTimeConverter.cs`.
- **Depends on:** DB-001.
- **Acceptance criteria:** tables and columns are snake_case; times round-trip as UTC.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DB-004: Entity configurations

- **Description:** One `IEntityTypeConfiguration<T>` per entity: keys, lengths, relationships, constraints.
- **Steps:**
  1. Max lengths matching the domain rules.
  2. Enums stored as strings (`HasConversion<string>()`) plus check constraints limiting them to known values.
  3. Check constraints: salary (non-negative, min ≤ max, ISO currency), `closed_at_utc` set exactly when terminal,
     note content not blank.
  4. Unique index `(owner_id, normalized_name)` on companies.
  5. Composite FK `(company_id, owner_id) → companies(id, owner_id)` so an application can't point at another user's
     company.
  6. Cascade deletes from an application to its children; `NoAction` from company to applications.
- **Where:** `Infrastructure/Persistence/Configurations/`.
- **Depends on:** DB-001, DOM-004…DOM-010.
- **Acceptance criteria:** the database rejects invalid data even if the application layer is bypassed
  (persistence tests).
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DB-005: Map the aggregate's private collections and the owned value object

- **Description:** EF Core must reach the aggregate's backing fields.
- **Steps:** `HasMany(a => a.Interviews).WithOne().HasForeignKey(i => i.JobApplicationId)` with
  `Navigation(...).UsePropertyAccessMode(PropertyAccessMode.Field)`; `OwnsOne(a => a.Salary)` mapped to
  `salary_min/max/currency`.
- **Where:** `Persistence/Configurations/JobApplicationConfiguration.cs`.
- **Depends on:** DB-004.
- **Acceptance criteria:** loading with `Include` and saving through aggregate methods round-trips children.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DB-006: Data access abstraction (`IApplicationDbContext` instead of repositories)

- **Description:** "Repository pattern where justified": here it isn't. `DbContext` is already a unit of work and
  `DbSet` a repository; wrapping them adds code without benefit. The Application layer depends on an interface
  exposing the `DbSet`s and `SaveChangesAsync`.
- **Steps:**
  1. `IApplicationDbContext` in `Application/Common/Interfaces` with `DbSet<Company>`, `DbSet<JobApplication>`, etc.
     and `SaveChangesAsync(CancellationToken)`.
  2. `ApplicationDbContext` implements it; register `services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>())`.
  3. Write down the decision in the README (when you'd add a repository: several data sources, or complex queries
     reused in many places).
- **Where:** `Application/Common/Interfaces/IApplicationDbContext.cs`.
- **Depends on:** DB-001.
- **Acceptance criteria:** services never reference `ApplicationDbContext` or Npgsql directly.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done (Application references `Microsoft.EntityFrameworkCore` for `DbSet` and LINQ; a
  deliberate trade-off).

#### [x] DB-007: Migrations

- **Description:** Versioned schema changes.
- **Steps:**
  1. `dotnet ef migrations add <Name> --project src/JobTracker.Infrastructure --startup-project src/JobTracker.API --output-dir Persistence/Migrations`.
  2. Review every generated migration before committing (data loss, defaults on new non-null columns).
  3. Raw SQL in migrations for what EF can't model (expression indexes, extensions).
- **Where:** `Infrastructure/Persistence/Migrations/`.
- **Depends on:** DB-004.
- **Acceptance criteria:** `dotnet ef database update` builds the schema from empty; the drift test (TEST-011)
  passes.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done: five migrations, InitialCreate to AddQueryIndexes.

#### [x] DB-008: Apply migrations on startup (dev and single-instance production)

- **Description:** Keep the database schema in step with the code without a manual step.
- **Steps:**
  1. `Database:MigrateOnStartup` setting (true in Development and Compose).
  2. `MigrateDatabaseAsync()` logs and applies pending migrations before the app serves requests.
- **Where:** `Infrastructure/Persistence/DatabaseMigrationExtensions.cs`, `API/Program.cs`.
- **Depends on:** DB-007.
- **Acceptance criteria:** a fresh database is migrated when the API starts.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done. See DEP-008 for the multi-instance alternative (migration bundle).

#### [x] DB-009: Indexes for the real queries

- **Description:** Index what the list, search and dashboard queries actually filter and sort by.
- **Steps:**
  1. Owner-leading composites: `job_applications(owner_id, status | applied_on | created_at_utc)`.
  2. Expression index for the default "recent" sort: `(owner_id, COALESCE(updated_at_utc, created_at_utc), id)`.
  3. `pg_trgm` GIN indexes on `upper(job_title)` and `companies.normalized_name` for `LIKE '%term%'`.
  4. `interviews(job_application_id, scheduled_at_utc)` and a partial index on pending interviews.
  5. Check plans with `EXPLAIN` (TEST-012).
- **Where:** `Persistence/Configurations/`, migration `AddQueryIndexes`.
- **Depends on:** DB-007, JOB-007.
- **Acceptance criteria:** `QueryPlanTests` pass; no sequential scan on a large table for list queries.
- **Priority:** Medium · **Difficulty:** Hard · **Scope:** MVP
- **In this repo:** done.

#### [x] DB-010: Optimistic concurrency

- **Description:** Two simultaneous edits of one application must not silently overwrite each other.
- **Steps:**
  1. Map PostgreSQL's `xmin` as a concurrency token: `Property<uint>("Version").IsRowVersion()`.
  2. Every change to the aggregate (including children) touches the application row.
  3. Map `DbUpdateConcurrencyException` to 409 (VAL-007).
- **Where:** `Persistence/Configurations/JobApplicationConfiguration.cs`.
- **Depends on:** DB-005.
- **Acceptance criteria:** `ConcurrencyTests`: the second of two concurrent status changes gets 409.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [ ] DB-011: Development seed data

- **Description:** A demo user with realistic data, so a fresh clone (or a reviewer) sees something in Swagger
  immediately.
- **Steps:**
  1. A `DevelopmentSeeder` in Infrastructure that runs only when `Database:SeedDemoData=true` (default true in
     Development, never in Production) and only if the demo user doesn't exist.
  2. Create the user through `UserManager` (so the password is hashed), then companies, applications in several
     statuses, interviews (past and upcoming) and notes **through the domain methods** (so rules hold).
  3. Use fictional company names and an `example.com` email; print the demo credentials in the startup log.
  4. Don't use `HasData` for this: it can't call domain methods or hash passwords.
- **Where:** `Infrastructure/Persistence/DevelopmentSeeder.cs`, `API/Program.cs`, `appsettings.Development.json`.
- **Depends on:** DB-008, AUTH-001, APP-008…APP-011.
- **Acceptance criteria:** a fresh `docker compose up` + `dotnet run` lets you log in as the demo user and see data;
  running it twice doesn't duplicate anything; Production never seeds.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** not started.
