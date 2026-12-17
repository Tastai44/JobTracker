# Part 1: Planning, environment and solution setup (Phases 0–2)

[Index](README.md) · **Part 1** · [Part 2](02-domain-infrastructure.md) · [Part 3](03-auth-application-api.md) · [Part 4](04-features.md) · [Part 5](05-validation-testing.md) · [Part 6](06-deployment-docs.md)

How a task reads: `[x]` done in this repository, `[ ]` not started or partly done (the **In this repo** line explains
which). **Scope** is MVP (needed for a complete portfolio project) or Optional (advanced, do after the MVP).

---

## Phase 0: Project planning and requirements

#### [x] PLAN-001: Define the scope and the MVP

- **Description:** Write down what the API does for whom, which features make the MVP, and which are deliberately
  left for later, so scope creep doesn't stall the project.
- **Steps:**
  1. Write a one-paragraph product statement (who, what problem, what the API offers).
  2. List the modules (auth, profile, companies, applications, status, interviews, notes, dashboard).
  3. Mark each feature MVP or Optional, using the split in this checklist's [index](README.md#mvp-completion-checklist).
  4. Write the non-goals (e.g. no front end, no email sending, no multi-tenant organisations).
- **Where:** `README.md` (overview, features); this checklist.
- **Depends on:** nothing.
- **Acceptance criteria:** a written MVP list you can check finished work against; every later task maps to a module.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done; see the README's Overview and Features.

#### [x] PLAN-002: Decide the application status workflow

- **Description:** The status workflow is the heart of the domain. Decide the statuses, the allowed transitions and
  which statuses are final, before writing entities.
- **Steps:**
  1. List the statuses and draw the transition table (from → allowed next statuses).
  2. Mark terminal (closed) statuses.
  3. Decide what's a status and what's an interview type. This repo models *Screening* and *Assessment* as interview
     types (`PhoneScreen`, `Technical`) inside the `Interviewing` status, rather than separate statuses; see DOM-012
     for adding them as statuses instead.
  4. Decide side effects (first interview moves Applied → Interviewing; closing cancels pending interviews).
- **Where:** `README.md` (Status workflow), `Domain/Entities/JobApplication.cs`.
- **Depends on:** PLAN-001.
- **Acceptance criteria:** a transition table in the README that the domain code and a test (TEST-002) both follow.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done: Wishlist, Applied, Interviewing, Offer, Accepted, Declined, Rejected, Withdrawn.
  Your brief's Screening, Interview and Assessment map to Interviewing plus interview types.

#### [x] PLAN-003: Design the REST resources and conventions

- **Description:** Decide URLs, verbs, status codes, paging and error format once, so every controller is consistent.
- **Steps:**
  1. Resources: `/api/companies`, `/api/applications`, nested `/api/applications/{id}/interviews` and `/notes`,
     cross-cutting `/api/interviews`, `/api/dashboard`, `/api/auth`.
  2. Verbs: GET read, POST create (201 + `Location`), PUT full update, DELETE (204), POST for actions
     (`/status`, `/outcome`).
  3. Paging: `?page=&pageSize=` with `{ items, page, pageSize, totalCount, totalPages, hasNextPage, hasPreviousPage }`.
  4. Errors: RFC 7807 problem details; 400 validation, 401, 404 (also for other users' data), 409 conflict,
     422 domain rule.
  5. JSON: camelCase, enums as strings, UTC times.
- **Where:** `README.md` (API documentation).
- **Depends on:** PLAN-001.
- **Acceptance criteria:** one documented convention, used by every endpoint.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] PLAN-004: Draft the data model

- **Description:** Sketch entities, relationships and ownership before writing code.
- **Steps:**
  1. Entities: User, Company, JobApplication, Interview, StatusChange, ApplicationNote; value object SalaryRange.
  2. Ownership: Company and JobApplication have `OwnerId`; children are reached through their application.
  3. Relationships and delete behaviour (an application's children cascade; a company with applications can't be
     deleted).
  4. Draw an ERD.
- **Where:** `README.md` (Database ERD).
- **Depends on:** PLAN-002.
- **Acceptance criteria:** an ERD that matches the migrations.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] PLAN-005: Write the non-functional requirements

- **Description:** Security, data isolation, performance and quality targets that apply across features.
- **Steps:** write down: every endpoint authenticated except register, login and health; users only see their own
  data; no stack traces in responses; passwords hashed by Identity; secrets never committed; list queries paged and
  indexed; async I/O with cancellation tokens; tests for each layer.
- **Where:** `README.md`, this checklist.
- **Depends on:** PLAN-001.
- **Acceptance criteria:** each requirement is covered by at least one task and one test in this checklist.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done (covered by AUTH-010, AUTH-011, VAL-003, DB-009, TEST-008/009).

#### [x] PLAN-006: Plan the weekly roadmap

- **Description:** Break the work into weekly milestones with a deliverable each.
- **Steps:** use the [suggested implementation order](README.md#suggested-implementation-order-from-scratch); commit at the end
  of each week.
- **Where:** git history.
- **Depends on:** PLAN-001.
- **Acceptance criteria:** one commit per milestone, each with passing tests.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done: eight weekly commits (Week 1 skeleton through Week 8 deployment).

---

## Phase 1: Development environment setup

#### [x] ENV-001: Install the .NET SDK and pin it

- **Description:** Install the SDK and pin the version so every machine and CI builds the same way.
- **Steps:**
  1. Install the SDK.
  2. `dotnet new globaljson --sdk-version <version> --roll-forward latestFeature`.
- **Where:** `global.json`.
- **Depends on:** nothing.
- **Acceptance criteria:** `dotnet --version` in the repo folder matches `global.json`; CI uses
  `global-json-file: global.json`.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done, on .NET 9 SDK 9.0.306. .NET 9 left support on 10 Nov 2026; see **ENV-007**.

#### [x] ENV-002: Set up the IDE and local tools

- **Description:** An IDE plus the EF Core CLI as a local tool, so migrations work the same for everyone.
- **Steps:**
  1. Visual Studio 2022/2026, Rider or VS Code with C# Dev Kit.
  2. `dotnet new tool-manifest` and `dotnet tool install dotnet-ef`.
  3. Commit `.config/dotnet-tools.json`; others run `dotnet tool restore`.
- **Where:** `.config/dotnet-tools.json`.
- **Depends on:** ENV-001.
- **Acceptance criteria:** `dotnet tool restore && dotnet ef --version` works on a fresh clone.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] ENV-003: Run PostgreSQL locally in Docker

- **Description:** A local database without installing PostgreSQL.
- **Steps:**
  1. Install Docker Desktop.
  2. `docker-compose.yml` with `postgres:17-alpine`, a named volume, dev-only credentials and a `pg_isready` health
     check.
  3. `docker compose up -d postgres`.
- **Where:** `docker-compose.yml`.
- **Depends on:** nothing.
- **Acceptance criteria:** `docker compose ps` shows postgres healthy; you can connect on `localhost:5432`.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] ENV-004: Initialise git with sensible ignores

- **Description:** Version control from day one, with build output and secrets ignored.
- **Steps:**
  1. `git init`, `dotnet new gitignore`.
  2. Add `.env`, `deploy/.env` and local settings files to `.gitignore`.
  3. Commit small, working steps.
- **Where:** `.gitignore`.
- **Depends on:** nothing.
- **Acceptance criteria:** `git status` is clean after a build; no secrets in `git log -p`.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] ENV-005: Create the GitHub repository and push

- **Description:** Publish the code; the CI workflow runs on the first push.
- **Steps:**
  1. Create an empty repository on GitHub (no README, licence or `.gitignore`).
  2. `git remote add origin https://github.com/<you>/JobTracker.git` and `git push -u origin main`.
  3. Check the Actions tab: the CI run must pass.
  4. Add a description, topics (`aspnetcore`, `clean-architecture`, `postgresql`, `rest-api`) and a website link
     once deployed.
- **Where:** GitHub.
- **Depends on:** ENV-004.
- **Acceptance criteria:** the repository is public, CI is green, and the README renders (including the Mermaid
  diagrams).
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** partly: the repository exists and `main` is pushed (PR #1 merged). **Decision (17 Dec 2026): the
  repository stays private**, so "public" no longer applies. Left open until the CI run on `main` is confirmed green.

#### [x] ENV-006: Install Postman and Newman

- **Description:** Manual API exploration and a scriptable collection run.
- **Steps:** install Postman; Newman runs with `npx newman` (Node.js 18+).
- **Where:** `postman/`.
- **Depends on:** nothing.
- **Acceptance criteria:** `npx newman --version` works.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done (Node 24 available).

#### [ ] ENV-007: Upgrade to .NET 10 LTS

- **Description:** Your brief targets .NET 8 and this repo targets .NET 9, but **both reached end of support on
  10 November 2026**: no more security fixes. .NET 10 is the current LTS, supported until November 2028. A portfolio
  project on an unsupported runtime is a red flag to reviewers.
- **Steps:**
  1. Install the .NET 10 SDK and update `global.json`.
  2. Change `<TargetFramework>` to `net10.0` in every project (or once in `Directory.Build.props`, see SOL-004).
  3. Update every `Microsoft.*` and `Npgsql.*` package to its 10.x version (EF Core 10, Npgsql 10, Identity, JwtBearer,
     OpenApi, Testing packages); update FluentValidation, Swashbuckle UI, xUnit and Testcontainers to current versions.
  4. Update the `Dockerfile` images to `mcr.microsoft.com/dotnet/sdk:10.0-alpine` and `aspnet:10.0-alpine`.
  5. Read the ASP.NET Core and EF Core 10 breaking-change lists; build, fix warnings, run every test.
  6. Check `dotnet ef migrations has-pending-model-changes` reports nothing (the migration drift test, TEST-011,
     also covers this).
  7. Update the README badges and tech stack.
- **Where:** `global.json`, all `*.csproj`, `Dockerfile`, `.github/workflows/ci.yml`, `README.md`.
- **Depends on:** ENV-001, TEST-005 (the integration tests catch regressions).
- **Acceptance criteria:** the solution builds on `net10.0` with no warnings, all tests pass, and the Docker image
  runs and passes its health check.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** not started.

---

## Phase 2: Solution and Clean Architecture setup

#### [x] SOL-001: Create the solution and the four projects

- **Description:** One solution with Domain, Application, Infrastructure and API projects.
- **Steps:**
  1. `dotnet new sln -n JobTracker`.
  2. `dotnet new classlib` for `JobTracker.Domain`, `JobTracker.Application`, `JobTracker.Infrastructure`;
     `dotnet new webapi --use-controllers` for `JobTracker.API`, all under `src/`.
  3. `dotnet sln add` each.
  4. Delete template files (`Class1.cs`, `WeatherForecast`).
- **Where:** `src/`.
- **Depends on:** ENV-001.
- **Acceptance criteria:** `dotnet build` succeeds with four projects.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] SOL-002: Add project references that follow the dependency rule

- **Description:** Dependencies point inward: Domain ← Application ← Infrastructure ← API.
- **Steps:**
  1. Application → Domain.
  2. Infrastructure → Application (and through it, Domain).
  3. API → Application, Infrastructure (Infrastructure only for DI registration in `Program.cs`).
  4. Domain references nothing, not even EF Core.
- **Where:** each `*.csproj`.
- **Depends on:** SOL-001.
- **Acceptance criteria:** Domain has no `PackageReference` to EF Core or ASP.NET Core; Application has no reference to
  Infrastructure.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] SOL-003: Create the test projects

- **Description:** One test project per layer that needs one.
- **Steps:**
  1. `dotnet new xunit` for `JobTracker.Domain.Tests`, `JobTracker.Application.Tests`,
     `JobTracker.API.IntegrationTests` under `tests/`.
  2. Reference the project under test.
  3. Add `Microsoft.AspNetCore.Mvc.Testing` and `Testcontainers.PostgreSql` to the integration tests.
- **Where:** `tests/`.
- **Depends on:** SOL-001.
- **Acceptance criteria:** `dotnet test` discovers and runs all three projects.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] SOL-004: Share build settings in `Directory.Build.props`

- **Description:** Set the target framework, nullable, implicit usings and warnings once, instead of in every
  `.csproj`.
- **Steps:**
  1. Create `Directory.Build.props` at the root with `TargetFramework`, `Nullable=enable`, `ImplicitUsings=enable`,
     `TreatWarningsAsErrors=true` (or at least for nullable warnings), `AnalysisLevel=latest-recommended`.
  2. Remove the duplicated properties from each project.
  3. Optional: central package versions in `Directory.Packages.props` (`ManagePackageVersionsCentrally`).
- **Where:** repository root.
- **Depends on:** SOL-001.
- **Acceptance criteria:** changing the framework in one file changes every project; the build has no warnings.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** Optional (makes ENV-007 a one-line change)
- **In this repo:** not started; each project sets these itself.

#### [x] SOL-005: Add DI registration per layer

- **Description:** Each layer registers its own services through an extension method, keeping `Program.cs` short.
- **Steps:**
  1. `Application/DependencyInjection.cs`: `AddApplication()` registers services and validators.
  2. `Infrastructure/DependencyInjection.cs`: `AddInfrastructure(configuration)` registers the DbContext, Identity, token
     service and health checks.
  3. `Program.cs` calls both.
- **Where:** `Application/DependencyInjection.cs`, `Infrastructure/DependencyInjection.cs`, `API/Program.cs`.
- **Depends on:** SOL-002.
- **Acceptance criteria:** `Program.cs` contains no individual service registrations for application services.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] SOL-006: Enforce the architecture with a test

- **Description:** A test that fails if someone adds a forbidden reference (e.g. Domain → EF Core).
- **Steps:**
  1. Add `NetArchTest.Rules` (or `ArchUnitNET`) to a test project.
  2. Assert: Domain depends on nothing in Application, Infrastructure, API, EF Core or ASP.NET Core; Application
     doesn't depend on Infrastructure or API; controllers don't use `ApplicationDbContext`.
- **Where:** `tests/JobTracker.Domain.Tests/Architecture/` (or a new `JobTracker.Architecture.Tests`).
- **Depends on:** SOL-002, SOL-003.
- **Acceptance criteria:** adding a forbidden `using` makes the test fail.
- **Priority:** Low · **Difficulty:** Easy · **Scope:** Optional
- **In this repo:** not started.
