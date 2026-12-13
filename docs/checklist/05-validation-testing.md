# Part 5: Validation, error handling and testing (Phases 9–10)

[Index](README.md) · [Part 1](01-planning-setup.md) · [Part 2](02-domain-infrastructure.md) · [Part 3](03-auth-application-api.md) · [Part 4](04-features.md) · **Part 5** · [Part 6](06-deployment-docs.md)

---

## Phase 9: Validation and error handling

Every error is an RFC 7807 problem details response (`application/problem+json`) with `status`, `title`, `detail`
where useful, and `traceId`; never a stack trace.

```json
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1", "title": "One or more validation errors occurred.",
  "status": 400, "errors": { "name": ["'Name' must not be empty."], "salary.min": ["…"] },
  "traceId": "00-…" }
```

#### [x] VAL-001: Validators for every request

- **Description:** Each request DTO has a validator; services validate before touching the domain.
- **Steps:** see APP-004; cover lengths, formats (URL, currency, email), ranges (paging, `months`, `days`), and
  cross-field rules (`appliedFrom ≤ appliedTo`, `salary.min ≤ max`).
- **Where:** `Application/*/…Validators.cs`.
- **Depends on:** APP-004.
- **Acceptance criteria:** validator unit tests for each rule (TEST-003).
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] VAL-002: Validation errors keyed by JSON field

- **Description:** Clients map errors to fields: keys must match the JSON (`salary.min`, not `Salary.Min`).
- **Steps:** set FluentValidation's property name resolver to camelCase paths (or convert when building the response).
- **Where:** `API/Infrastructure/GlobalExceptionHandler.cs` / FluentValidation config.
- **Depends on:** VAL-001.
- **Acceptance criteria:** `ErrorResponseTests` checks `name`, `salary.min`.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] VAL-003: Global exception handling

- **Description:** One place maps exceptions to responses; controllers have no try/catch.
- **Steps:**
  1. `GlobalExceptionHandler : IExceptionHandler` (the modern replacement for custom exception middleware).
  2. Map: `ValidationException` → 400, `UnauthorizedException` → 401, `NotFoundException` → 404,
     `ConflictException`/`BusinessConflictException`/`DbUpdateConcurrencyException` → 409, `DomainException` → 422,
     anything else → 500 with a generic message (log the exception, never return it).
  3. `AddExceptionHandler<GlobalExceptionHandler>()`, `AddProblemDetails()`, `app.UseExceptionHandler()` first in the
     pipeline.
- **Where:** `API/Infrastructure/GlobalExceptionHandler.cs`, `API/Program.cs`.
- **Depends on:** APP-005, DOM-003.
- **Acceptance criteria:** an unexpected exception returns 500 problem details without exception text, and is logged.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] VAL-004: Framework errors in the same format

- **Description:** MVC itself produces some errors (malformed JSON, unknown enum, wrong content type, wrong method).
  They must look like all the others.
- **Steps:**
  1. `UseStatusCodePages()` for bare status codes (404 unknown route, 405).
  2. A result filter forcing `application/problem+json` on `ProblemDetails` results, because `[Produces("application/json")]`
     otherwise wins. Register it as an instance with `IOrderedFilter.Order = int.MaxValue`.
- **Where:** `API/Infrastructure/ProblemJsonResultFilter.cs`, `API/Program.cs`.
- **Depends on:** VAL-003.
- **Acceptance criteria:** malformed JSON → 400, `text/plain` body → 415, `DELETE /api/applications` → 405 with `Allow`,
  all as problem+json (`ErrorResponseTests`).
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] VAL-005: 409 versus 422

- **Description:** Distinguish "valid request, but conflicts with current state" (409) from "breaks a business rule
  on its own" (422), so clients know whether retrying after a change can help.
- **Steps:** `BusinessConflictException` for state conflicts (invalid transition, closed application, clash);
  `DomainException` for input rules (interview before applied date). Document both in the README errors table.
- **Depends on:** VAL-003.
- **Acceptance criteria:** examples of each tested, with distinct titles.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] VAL-006: Concurrency conflicts → 409

- **Depends on:** DB-010, VAL-003.
- **Acceptance criteria:** `ConcurrencyTests`; the message says to reload and retry.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] VAL-007: Consistent response format (decision)

- **Description:** Your brief asks for a "consistent API response format". Two options: wrap every response in an
  envelope (`{ success, data, errors }`), or return resources directly and errors as problem details. This repo uses
  the second: it's the HTTP standard (RFC 9457/7807), what ASP.NET Core produces natively, what Swagger documents
  well, and status codes already say success or failure.
- **Steps:** write the decision in the README; keep paged lists in one shape (`PagedResult`).
- **Depends on:** VAL-003, APP-006.
- **Acceptance criteria:** every success is the resource (or a page), every error problem details.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done (README "Errors"); consider adding one sentence explaining the choice.

#### [ ] VAL-008: Structured logging

- **Description:** Logs that can be searched by field (user id, trace id, status) rather than plain text. The app
  uses the default console logger with no configuration.
- **Steps:**
  1. Production: JSON console logs (`builder.Logging.AddJsonConsole()` with `IncludeScopes = true`) or Serilog
     (`Serilog.AspNetCore`, `UseSerilogRequestLogging`). Docker collects stdout, so no file sinks.
  2. Log with message templates, not interpolation: `logger.LogInformation("Application {ApplicationId} moved to {Status}", id, status)`.
  3. One request log line per request (method, path, status, duration): `app.UseHttpLogging()` with a minimal field set,
     or Serilog request logging.
  4. Add the user id to the log scope after authentication (small middleware).
  5. **Never log** passwords, tokens, the `Authorization` header or full request bodies; keep EF SQL logging at
     Warning in Production.
  6. Log levels per environment in `appsettings.Production.json`.
- **Where:** `API/Program.cs`, `appsettings*.json`, services where events matter (sign-in failures, lockouts,
  status changes).
- **Depends on:** VAL-003.
- **Acceptance criteria:** `docker logs` shows one JSON object per line with `TraceId` and `UserId`; a login request
  doesn't log the password.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** not started.

#### [x] VAL-009: Trace ids in errors

- **Description:** Users can quote an id that matches the server log.
- **Steps:** `ProblemDetails` includes `traceId` (`Activity.Current?.Id ?? HttpContext.TraceIdentifier`).
- **Depends on:** VAL-003.
- **Acceptance criteria:** every error has `traceId`.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

---

## Phase 10: Unit and integration testing

```bash
dotnet test                                         # all (integration tests need Docker)
dotnet test tests/JobTracker.Domain.Tests           # fast, no dependencies
dotnet test tests/JobTracker.Application.Tests      # SQLite in memory
dotnet test tests/JobTracker.API.IntegrationTests   # Testcontainers PostgreSQL
```

#### [x] TEST-001: Domain unit tests (business rules)

- **Description:** Every entity rule, without a database.
- **Steps:** one test class per entity; test both the allowed and refused case of each rule; assert the exact
  exception type (`DomainException` vs `BusinessConflictException`).
- **Where:** `tests/JobTracker.Domain.Tests/Entities/`, `ValueObjects/`.
- **Depends on:** DOM-003…DOM-010.
- **Acceptance criteria:** each rule in the README's business-rules list has a test.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-002: Status transition matrix test

- **Description:** All 64 from→to pairs checked against the documented table, so the code and README can't drift.
- **Where:** `tests/JobTracker.Domain.Tests/Entities/StatusTransitionMatrixTests.cs`.
- **Depends on:** DOM-007.
- **Acceptance criteria:** adding a status without updating the table fails the test.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-003: Validator tests

- **Where:** `tests/JobTracker.Application.Tests/Validation/`.
- **Depends on:** VAL-001.
- **Acceptance criteria:** each rule has a valid and an invalid case.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-004: Application service tests

- **Description:** Services against a real (in-memory SQLite) database through a test `DbContext` with the same query
  filters; `FakeTimeProvider` fixes the date.
- **Steps:** `TestDatabase`, `ServiceTestBase` helpers; test success paths, not found, ownership (switch
  `CurrentUserId`), validation, conflicts, filters, sorting, paging, dashboard figures.
- **Where:** `tests/JobTracker.Application.Tests/Services/`, `Support/`.
- **Depends on:** APP-007…APP-011.
- **Acceptance criteria:** every public service method has tests.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-005: Integration test infrastructure

- **Description:** The real app against real PostgreSQL.
- **Steps:** `PostgresApiFactory : WebApplicationFactory<Program>, IAsyncLifetime` starting a Testcontainers
  `postgres:17-alpine`; apply migrations; test settings (signing key, rate limit off); helpers
  `CreateAuthenticatedClientAsync`, `CreateUserAsync`; an xUnit collection fixture so the container starts once.
- **Where:** `tests/JobTracker.API.IntegrationTests/Infrastructure/`.
- **Depends on:** SOL-003, DB-007.
- **Acceptance criteria:** tests run on any machine with Docker, including CI.
- **Priority:** Critical · **Difficulty:** Hard · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-006: Endpoint (controller) integration tests per feature

- **Description:** Each endpoint over HTTP: status codes, `Location`, bodies, filters.
- **Where:** `tests/JobTracker.API.IntegrationTests/Endpoints/*EndpointsTests.cs`.
- **Depends on:** TEST-005, Phase 8 features.
- **Acceptance criteria:** every endpoint has at least a success and a failure test.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-007: Authentication tests

- **Description:** Register, login, lockout and rejected tokens.
- **Steps:** tokens that are malformed, unsigned (`alg: none`), signed with another key, expired, wrong issuer/audience,
  missing or non-GUID `sub` → 401; identical messages for unknown email and wrong password.
- **Where:** `Endpoints/AuthEndpointsTests.cs`, `Application.Tests/Auth/AuthServiceTests.cs`.
- **Depends on:** AUTH-005…AUTH-007.
- **Acceptance criteria:** all rejected-token cases covered.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-008: Authorization coverage test

- **Description:** Discover every mapped endpoint and call it without a token.
- **Steps:** enumerate `EndpointDataSource`, substitute route parameters, expect 401 except an explicit anonymous
  allow-list; assert the allow-list equals the set of `[AllowAnonymous]` endpoints.
- **Where:** `Endpoints/AuthorizationCoverageTests.cs`.
- **Depends on:** AUTH-009.
- **Acceptance criteria:** a new unprotected endpoint fails the test automatically.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-009: User data isolation tests

- **Description:** User B can't see or change user A's data through any endpoint.
- **Where:** `Endpoints/OwnershipEndpointsTests.cs`, service tests.
- **Depends on:** AUTH-010.
- **Acceptance criteria:** 404 for every resource and verb; lists and dashboard exclude A's data.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-010: Validation and error-handling tests

- **Description:** The error contract for every status code.
- **Where:** `Endpoints/ErrorResponseTests.cs`.
- **Depends on:** VAL-003, VAL-004.
- **Acceptance criteria:** 400/401/404/405/409/415/422 all problem+json with `status`, `title`, `traceId`, no exception
  text.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-011: Database tests

- **Description:** Persistence behaviour EF Core and PostgreSQL must guarantee.
- **Steps:** round-trip of the aggregate; check constraints reject bad rows; cascade deletes; concurrency token;
  **migration drift test** (`Model_HasNoChangesMissingFromMigrations` fails if the model changes without a migration).
- **Where:** `tests/JobTracker.API.IntegrationTests/Persistence/`.
- **Depends on:** DB-004…DB-010.
- **Acceptance criteria:** tests pass against a freshly migrated database.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] TEST-012: Query plan tests

- **Description:** Check EF Core's SQL can use the intended indexes.
- **Where:** `Persistence/QueryPlanTests.cs`.
- **Depends on:** DB-009.
- **Acceptance criteria:** `EXPLAIN` uses the index for each list query.
- **Priority:** Low · **Difficulty:** Hard · **Scope:** Optional
- **In this repo:** done.

#### [x] TEST-013: Production hosting tests

- **Description:** Forwarded headers, HSTS, public docs switch, rate limit.
- **Where:** `Endpoints/ProductionHostingTests.cs`.
- **Depends on:** AUTH-012, DEP-007.
- **Acceptance criteria:** pass in the Production environment configuration.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [ ] TEST-014: Run the Postman collection end to end

- **Description:** The collection has 46 requests with tests but has **never been run against the API**; it was only
  checked offline (valid JSON, scripts parse, variables defined).
- **Steps:**
  1. `docker compose up -d --build` (API on 8080) or `dotnet run` (5037).
  2. `npx newman run postman/JobTracker.postman_collection.json -e postman/JobTracker.local.postman_environment.json --env-var baseUrl=http://localhost:8080`.
  3. Fix any failing request or assertion; save a few real responses as Postman examples.
  4. Optional: run Newman in CI against the Compose stack (DEP-009).
- **Where:** `postman/`.
- **Depends on:** all features, DOC-005.
- **Acceptance criteria:** all 46 requests and their tests pass twice in a row against the same database.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not done.

#### [ ] TEST-015: Code coverage report

- **Steps:** `dotnet test --collect:"XPlat Code Coverage"` (coverlet, already in the xUnit template); ReportGenerator
  for HTML; publish in CI; look for untested branches rather than chasing a percentage.
- **Where:** CI workflow.
- **Depends on:** DEP-009.
- **Acceptance criteria:** a coverage report is produced per CI run.
- **Priority:** Low · **Difficulty:** Easy · **Scope:** Optional
- **In this repo:** not started.

#### [ ] TEST-016: Tests for each new feature

- **Description:** Every open feature task (PROF-…, JOB-003, JOB-011, DASH-005/006, API-007, AUTH-014, DB-011) ships
  with unit and integration tests, following the patterns above.
- **Depends on:** the feature task.
- **Acceptance criteria:** the test count goes up with every feature; `dotnet test` stays green.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** ongoing.
