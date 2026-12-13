# Job Application Tracker API: development checklist

A task-by-task engineering checklist for this project, organised in 13 phases and split into six parts. Each task
has an ID, description, implementation steps, project and folder, dependencies, acceptance criteria, priority,
difficulty and scope (MVP or Optional).

**Ticks reflect this repository as of 13 December 2026.** `[x]` means the task is done and covered by tests. `[ ]` means
not started or partly done; the task's **In this repo** line says which. When you finish a task, tick it in its part
file, then run `node docs/checklist/build-index.mjs` to refresh the summary and master list below.

| Part | Phases | Contents |
|---|---|---|
| [Part 1](01-planning-setup.md) | 0–2 | Planning, environment, solution and Clean Architecture setup |
| [Part 2](02-domain-infrastructure.md) | 3–4 | Domain layer; infrastructure and database |
| [Part 3](03-auth-application-api.md) | 5–7 | Authentication and authorization; application layer; controllers |
| [Part 4](04-features.md) | 8 | Features: profile, companies, applications, status, interviews, notes, dashboard (with endpoint examples) |
| [Part 5](05-validation-testing.md) | 9–10 | Validation and error handling; unit and integration tests |
| [Part 6](06-deployment-docs.md) | 11–12 | Docker, deployment, CI/CD; documentation and final review |

## Where this repo differs from the brief

The brief was written before most of the project existed. Five differences matter:

1. **.NET version.** The brief says .NET 8; the repo uses .NET 9. **Both reached end of support on 10 November 2026**,
   so neither gets security fixes now. The checklist targets **.NET 10 (LTS, supported to November 2028)**, and
   [ENV-007](01-planning-setup.md#--env-007-upgrade-to-net-10-lts) is a critical open task.
   Everything else in the checklist works the same on .NET 8, 9 and 10.
2. **Statuses.** The brief lists Screening, Interview and Assessment as statuses. The repo uses Interviewing plus
   interview types (`PhoneScreen`, `Technical`, …), and adds Accepted and Declined after Offer. See
   [PLAN-002](01-planning-setup.md#x-plan-002-decide-the-application-status-workflow) for the reasoning and
   [DOM-012](02-domain-infrastructure.md#--dom-012-add-screening-and-assessment-as-statuses) to add them.
3. **No repositories.** `IApplicationDbContext` exposes EF Core's `DbSet`s, which already are repositories; wrapping
   them would add code without benefit ([DB-006](02-domain-infrastructure.md#x-db-006-data-access-abstraction-iapplicationdbcontext-instead-of-repositories)).
4. **No response envelope.** Successes return the resource; errors return RFC 7807 problem details
   ([VAL-007](05-validation-testing.md#x-val-007-consistent-response-format-decision)).
5. **Exception handling.** Uses `IExceptionHandler` instead of custom middleware (the current ASP.NET Core approach),
   so there's no `Middleware` folder.

## Progress summary

<!-- summary:start -->
| Measure | Count |
|---|---|
| Phases | 13 (0–12) |
| Features (modules A–K in the brief) | 11 |
| Task groups (ID prefixes) | 20 |
| **Total tasks** | **181** |
| Done in this repository | 140 |
| Open | 41 |
| Critical tasks | 64 (open: 6) |
| MVP tasks | 167 (open: 28) |
| Optional tasks | 14 (open: 13) |

**Estimated time** (model: Easy 2 h, Medium 5 h, Hard 10 h, including tests and docs):

| Scope | Hours | At ~10 h/week (part-time) |
|---|---|---|
| Whole project from scratch | ~620 h | ~62 weeks |
| Remaining MVP work in this repo | ~86 h | ~9 weeks |
| Remaining optional work | ~58 h | ~6 weeks |

Add time for waiting on accounts, DNS and certificates (DEP-011/012), which isn't coding time.
<!-- summary:end -->

## What's left, in order

The open MVP work, grouped so each step builds on the previous one:

1. **Publish** (unblocks CI and everything public): ENV-005 create the GitHub repo and push → DOC-007 commit the docs.
2. **Supported runtime:** ENV-007 upgrade to .NET 10 (do this before adding features, so new code is written once).
   SOL-004 first makes it a one-line change.
3. **Verify what exists:** TEST-014 run the Postman collection end to end.
4. **Missing features** (independent of each other, any order): JOB-011 location filter, JOB-003 description,
   DASH-005 interview success rate, DASH-006 applications by company, API-007 CORS, DB-011 seed data.
5. **Profile and account** (in this order): APP-012 → PROF-001 → PROF-004 → PROF-002 → PROF-003 → PROF-006, then
   AUTH-014 logout strategy (uses the security stamp that PROF-004 updates).
6. **Operability:** VAL-008 structured logging.
7. **Go live:** DEP-011 server and domain → DEP-012 deploy → DEP-013 monitoring → DEP-014 backups.
8. **Finish:** REV-001 security review → REV-002 clean-up → DOC-008 licence → REV-003 production readiness.

TEST-016 (tests for each new feature) and DOC-009 (docs for each new feature) apply to every step.

## Suggested implementation order (from scratch)

For someone building the project from the start, the order the phases were built in here, one week each:

| Week | Phases / tasks | Deliverable |
|---|---|---|
| 1 | Phase 0–2, DOM-001…DOM-008 | Solution skeleton, domain model with tests |
| 2 | DB-001…DB-007, API-001…API-005, COMP-* | Company CRUD on PostgreSQL, Swagger |
| 3 | JOB-001…JOB-006, JOB-014, STAT-* | Application CRUD and status workflow |
| 4 | AUTH-001…AUTH-011, AUTH-013 | Authentication, authorization, data isolation |
| 5 | DOM-009, DOM-010, INT-*, NOTE-*, DB-010 | Interviews, notes, concurrency |
| 6 | JOB-007…JOB-013, DASH-*, DB-009 | Filtering, search, paging, dashboard, indexes |
| 7 | Phase 9 and 10, DOC-005 | Full test suite, error contract, Postman |
| 8 | Phase 11 | Docker, HTTPS, CI, deployment |
| 9 | PROF-*, AUTH-014, API-007, VAL-008, DB-011 | Profile, logout strategy, CORS, logging, seed data |
| 10 | Phase 12, ENV-007, DEP-011…DEP-014 | Live deployment, review, documentation |

## Dependencies: what can be built independently

**Strict chain (each needs the previous):** solution setup (SOL) → domain entities (DOM-001…DOM-006) → DbContext and
configurations (DB-001…DB-005) → first migration (DB-007) → services (APP) → controllers (API) → integration tests
(TEST-005/006). Nothing user-facing works until this chain is in place.

**Needs authentication first:** data isolation (AUTH-010) needs current-user identification (AUTH-008), which needs
token validation (AUTH-005). Every feature that stores user data needs AUTH-010; add authentication early
(week 4 here) so you don't retrofit ownership into many services. Profile tasks (PROF) need Identity (AUTH-001).

**Needs the application aggregate:** interviews (INT), notes (NOTE), status changes (STAT) and the dashboard (DASH)
all hang off `JobApplication` (DOM-006, JOB-001).

**Independent once the core exists (any order, can be done in parallel):**

- Filters and sorts: each one (JOB-008…JOB-013, JOB-011) is a separate small change.
- Dashboard figures: DASH-005, DASH-006, DASH-007 don't depend on each other.
- Cross-cutting: CORS (API-007), structured logging (VAL-008), rate limiting (AUTH-012), seed data (DB-011).
- Docs: README sections, Postman requests, screenshots.
- Docker files (DEP-001…DEP-004) need only a running API, not every feature.

**Needs a deployed API:** monitoring (DEP-013), backups (DEP-014), continuous deployment (DEP-015) and the final
review (REV-003).

## MVP completion checklist

The project is a complete portfolio MVP when every MVP task is ticked. The **open** MVP tasks:

<!-- mvp-open:start -->
- [ ] [ENV-005](01-planning-setup.md#--env-005-create-the-github-repository-and-push) Create the GitHub repository and push (Critical, Easy)
- [ ] [ENV-007](01-planning-setup.md#--env-007-upgrade-to-net-10-lts) Upgrade to .NET 10 LTS (Critical, Medium)
- [ ] [DB-011](02-domain-infrastructure.md#--db-011-development-seed-data) Development seed data (Medium, Medium)
- [ ] [AUTH-014](03-auth-application-api.md#--auth-014-logout-and-token-revocation-strategy) Logout and token revocation strategy (Medium, Medium)
- [ ] [APP-012](03-auth-application-api.md#--app-012-profileservice) `ProfileService` (High, Medium)
- [ ] [API-007](03-auth-application-api.md#--api-007-cors-configuration) CORS configuration (Medium, Easy)
- [ ] [PROF-001](04-features.md#--prof-001-get-the-current-users-profile) Get the current user's profile (High, Easy)
- [ ] [PROF-002](04-features.md#--prof-002-update-the-profile) Update the profile (Medium, Easy)
- [ ] [PROF-003](04-features.md#--prof-003-change-email) Change email (Medium, Medium)
- [ ] [PROF-004](04-features.md#--prof-004-change-password) Change password (High, Easy)
- [ ] [PROF-006](04-features.md#--prof-006-delete-account) Delete account (Medium, Easy)
- [ ] [JOB-003](04-features.md#--job-003-job-description-field) Job description field (Medium, Easy)
- [ ] [JOB-011](04-features.md#--job-011-filter-by-location) Filter by location (Medium, Easy)
- [ ] [DASH-005](04-features.md#--dash-005-interview-success-rate) Interview success rate (Medium, Easy)
- [ ] [DASH-006](04-features.md#--dash-006-applications-by-company) Applications by company (Medium, Easy)
- [ ] [VAL-008](05-validation-testing.md#--val-008-structured-logging) Structured logging (Medium, Medium)
- [ ] [TEST-014](05-validation-testing.md#--test-014-run-the-postman-collection-end-to-end) Run the Postman collection end to end (High, Easy)
- [ ] [TEST-016](05-validation-testing.md#--test-016-tests-for-each-new-feature) Tests for each new feature (High, Medium)
- [ ] [DEP-011](06-deployment-docs.md#--dep-011-provision-a-server-and-a-domain) Provision a server and a domain (Critical, Medium)
- [ ] [DEP-012](06-deployment-docs.md#--dep-012-deploy-the-api) Deploy the API (Critical, Medium)
- [ ] [DEP-013](06-deployment-docs.md#--dep-013-production-health-monitoring) Production health monitoring (Medium, Easy)
- [ ] [DEP-014](06-deployment-docs.md#--dep-014-backups-and-restore-test) Backups and restore test (Medium, Easy)
- [ ] [DOC-007](06-deployment-docs.md#--doc-007-commit-and-push-the-documentation) Commit and push the documentation (High, Easy)
- [ ] [DOC-008](06-deployment-docs.md#--doc-008-licence) Licence (Low, Easy)
- [ ] [DOC-009](06-deployment-docs.md#--doc-009-keep-docs-in-step-with-new-features) Keep docs in step with new features (Medium, Easy)
- [ ] [REV-001](06-deployment-docs.md#--rev-001-security-review) Security review (Critical, Medium)
- [ ] [REV-002](06-deployment-docs.md#--rev-002-code-review-and-clean-up) Code review and clean-up (Medium, Easy)
- [ ] [REV-003](06-deployment-docs.md#--rev-003-final-production-readiness-review) Final production-readiness review (Critical, Easy)
<!-- mvp-open:end -->

## Optional advanced features checklist

Do these after the MVP; they add depth but aren't needed to call the project complete.

<!-- optional:start -->
- [ ] [SOL-004](01-planning-setup.md#--sol-004-share-build-settings-in-directorybuildprops) Share build settings in `Directory.Build.props` (Medium, Easy)
- [ ] [SOL-006](01-planning-setup.md#--sol-006-enforce-the-architecture-with-a-test) Enforce the architecture with a test (Low, Easy)
- [ ] [DOM-011](02-domain-infrastructure.md#--dom-011-inject-time-into-the-domain) Inject time into the domain (Low, Medium)
- [ ] [DOM-012](02-domain-infrastructure.md#--dom-012-add-screening-and-assessment-as-statuses) Add Screening and Assessment as statuses (Low, Medium)
- [ ] [AUTH-015](03-auth-application-api.md#--auth-015-refresh-tokens) Refresh tokens (Low, Hard)
- [ ] [AUTH-016](03-auth-application-api.md#--auth-016-roles-and-an-admin-policy) Roles and an admin policy (Low, Medium)
- [ ] [API-008](03-auth-application-api.md#--api-008-api-versioning) API versioning (Low, Medium)
- [ ] [PROF-005](04-features.md#--prof-005-user-preferences) User preferences (Low, Medium)
- [ ] [INT-006](04-features.md#--int-006-separate-meeting-link-and-feedback-fields) Separate meeting link and feedback fields (Low, Easy)
- [ ] [DASH-007](04-features.md#--dash-007-activity-trends) Activity trends (Low, Medium)
- [x] [TEST-012](05-validation-testing.md#x-test-012-query-plan-tests) Query plan tests (Low, Hard)
- [ ] [TEST-015](05-validation-testing.md#--test-015-code-coverage-report) Code coverage report (Low, Easy)
- [ ] [DEP-008](06-deployment-docs.md#--dep-008-production-database-migrations) Production database migrations (Medium, Medium)
- [ ] [DEP-015](06-deployment-docs.md#--dep-015-continuous-deployment) Continuous deployment (Low, Medium)
<!-- optional:end -->

## Final production-readiness checklist

Tick each before calling the deployment production-ready (REV-003).

**Security**

- [ ] Runtime supported (.NET 10 LTS) and no vulnerable packages (`dotnet list package --vulnerable --include-transitive`)
- [ ] Dependabot (or Renovate) enabled for NuGet, Docker and GitHub Actions
- [ ] No secrets in git history; production secrets only in `deploy/.env` on the server, with `chmod 600`
- [x] Every endpoint requires authentication except register, login and health (`AuthorizationCoverageTests`)
- [x] Users only see their own data; other users' ids return 404 (`OwnershipEndpointsTests`)
- [x] Passwords hashed by Identity; lockout and per-IP rate limiting on sign-in
- [x] JWT signing key ≥ 32 bytes, validated at startup; short token lifetime
- [ ] Logout/revocation strategy documented (AUTH-014)
- [ ] CORS limited to known origins (API-007)
- [x] HTTPS only: http redirects, HSTS, valid certificate
- [x] No stack traces or exception messages in responses
- [ ] Passwords, tokens and `Authorization` headers never logged (VAL-008)
- [x] Container runs as non-root; database not reachable from the internet
- [ ] Server hardened: SSH keys only, firewall (22/80/443), automatic security updates

**Reliability**

- [x] `/health/live` and `/health/ready`; Docker health checks; `restart: unless-stopped`
- [ ] External uptime monitor with alerts (DEP-013)
- [ ] Nightly backups copied off the server, and a restore tested (DEP-014)
- [x] Migrations applied automatically and reviewed before merge; drift test in CI
- [x] Optimistic concurrency on applications
- [ ] Structured logs with trace and user ids (VAL-008)

**Quality and delivery**

- [x] All tests pass in CI (unit, service, integration against PostgreSQL)
- [ ] Postman collection passes against the deployed API (TEST-014, DEP-012)
- [ ] CI green on GitHub and the image published to GHCR (ENV-005, DEP-010)
- [ ] No compiler warnings; formatter check in CI (REV-002)

**Documentation**

- [x] README: overview, features, stack, architecture, ERD, installation, environment variables, API docs, Postman,
  testing, deployment, screenshots
- [ ] README shows the live URL (DEP-012)
- [x] Swagger UI public with descriptions and examples
- [ ] Licence file (DOC-008)

## Master checklist

All tasks, by phase. Links go to the full task.

<!-- master:start -->
**Phase 0: Project planning and requirements**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [PLAN-001](01-planning-setup.md#x-plan-001-define-the-scope-and-the-mvp) | Define the scope and the MVP | Critical | Easy | MVP |
| [x] | [PLAN-002](01-planning-setup.md#x-plan-002-decide-the-application-status-workflow) | Decide the application status workflow | Critical | Medium | MVP |
| [x] | [PLAN-003](01-planning-setup.md#x-plan-003-design-the-rest-resources-and-conventions) | Design the REST resources and conventions | High | Medium | MVP |
| [x] | [PLAN-004](01-planning-setup.md#x-plan-004-draft-the-data-model) | Draft the data model | High | Medium | MVP |
| [x] | [PLAN-005](01-planning-setup.md#x-plan-005-write-the-non-functional-requirements) | Write the non-functional requirements | High | Easy | MVP |
| [x] | [PLAN-006](01-planning-setup.md#x-plan-006-plan-the-weekly-roadmap) | Plan the weekly roadmap | Medium | Easy | MVP |

**Phase 1: Development environment setup**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [ENV-001](01-planning-setup.md#x-env-001-install-the-net-sdk-and-pin-it) | Install the .NET SDK and pin it | Critical | Easy | MVP |
| [x] | [ENV-002](01-planning-setup.md#x-env-002-set-up-the-ide-and-local-tools) | Set up the IDE and local tools | High | Easy | MVP |
| [x] | [ENV-003](01-planning-setup.md#x-env-003-run-postgresql-locally-in-docker) | Run PostgreSQL locally in Docker | Critical | Easy | MVP |
| [x] | [ENV-004](01-planning-setup.md#x-env-004-initialise-git-with-sensible-ignores) | Initialise git with sensible ignores | Critical | Easy | MVP |
| [ ] | [ENV-005](01-planning-setup.md#--env-005-create-the-github-repository-and-push) | Create the GitHub repository and push | Critical | Easy | MVP |
| [x] | [ENV-006](01-planning-setup.md#x-env-006-install-postman-and-newman) | Install Postman and Newman | Medium | Easy | MVP |
| [ ] | [ENV-007](01-planning-setup.md#--env-007-upgrade-to-net-10-lts) | Upgrade to .NET 10 LTS | Critical | Medium | MVP |

**Phase 2: Solution and Clean Architecture setup**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [SOL-001](01-planning-setup.md#x-sol-001-create-the-solution-and-the-four-projects) | Create the solution and the four projects | Critical | Easy | MVP |
| [x] | [SOL-002](01-planning-setup.md#x-sol-002-add-project-references-that-follow-the-dependency-rule) | Add project references that follow the dependency rule | Critical | Easy | MVP |
| [x] | [SOL-003](01-planning-setup.md#x-sol-003-create-the-test-projects) | Create the test projects | Critical | Easy | MVP |
| [ ] | [SOL-004](01-planning-setup.md#--sol-004-share-build-settings-in-directorybuildprops) | Share build settings in `Directory.Build.props` | Medium | Easy | Optional |
| [x] | [SOL-005](01-planning-setup.md#x-sol-005-add-di-registration-per-layer) | Add DI registration per layer | High | Easy | MVP |
| [ ] | [SOL-006](01-planning-setup.md#--sol-006-enforce-the-architecture-with-a-test) | Enforce the architecture with a test | Low | Easy | Optional |

**Phase 3: Domain layer**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [DOM-001](02-domain-infrastructure.md#x-dom-001-base-entity) | Base entity | Critical | Easy | MVP |
| [x] | [DOM-002](02-domain-infrastructure.md#x-dom-002-enums) | Enums | Critical | Easy | MVP |
| [x] | [DOM-003](02-domain-infrastructure.md#x-dom-003-domain-exceptions-and-guard-clauses) | Domain exceptions and guard clauses | Critical | Easy | MVP |
| [x] | [DOM-004](02-domain-infrastructure.md#x-dom-004-company-entity) | `Company` entity | Critical | Easy | MVP |
| [x] | [DOM-005](02-domain-infrastructure.md#x-dom-005-salaryrange-value-object) | `SalaryRange` value object | High | Easy | MVP |
| [x] | [DOM-006](02-domain-infrastructure.md#x-dom-006-jobapplication-aggregate-root) | `JobApplication` aggregate root | Critical | Medium | MVP |
| [x] | [DOM-007](02-domain-infrastructure.md#x-dom-007-status-transitions-with-validation) | Status transitions with validation | Critical | Medium | MVP |
| [x] | [DOM-008](02-domain-infrastructure.md#x-dom-008-statuschange-history-entry) | `StatusChange` history entry | High | Easy | MVP |
| [x] | [DOM-009](02-domain-infrastructure.md#x-dom-009-interview-entity-and-its-rules) | `Interview` entity and its rules | Critical | Medium | MVP |
| [x] | [DOM-010](02-domain-infrastructure.md#x-dom-010-applicationnote-entity) | `ApplicationNote` entity | High | Easy | MVP |
| [ ] | [DOM-011](02-domain-infrastructure.md#--dom-011-inject-time-into-the-domain) | Inject time into the domain | Low | Medium | Optional |
| [ ] | [DOM-012](02-domain-infrastructure.md#--dom-012-add-screening-and-assessment-as-statuses) | Add Screening and Assessment as statuses | Low | Medium | Optional |

**Phase 4: Infrastructure and database**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [DB-001](02-domain-infrastructure.md#x-db-001-add-ef-core-with-npgsql-and-the-dbcontext) | Add EF Core with Npgsql and the `DbContext` | Critical | Medium | MVP |
| [x] | [DB-002](02-domain-infrastructure.md#x-db-002-connection-string-and-secrets-handling) | Connection string and secrets handling | Critical | Easy | MVP |
| [x] | [DB-003](02-domain-infrastructure.md#x-db-003-snake_case-naming-and-utc-timestamps) | snake_case naming and UTC timestamps | High | Easy | MVP |
| [x] | [DB-004](02-domain-infrastructure.md#x-db-004-entity-configurations) | Entity configurations | Critical | Medium | MVP |
| [x] | [DB-005](02-domain-infrastructure.md#x-db-005-map-the-aggregates-private-collections-and-the-owned-value-object) | Map the aggregate's private collections and the owned value object | Critical | Medium | MVP |
| [x] | [DB-006](02-domain-infrastructure.md#x-db-006-data-access-abstraction-iapplicationdbcontext-instead-of-repositories) | Data access abstraction (`IApplicationDbContext` instead of repositories) | High | Easy | MVP |
| [x] | [DB-007](02-domain-infrastructure.md#x-db-007-migrations) | Migrations | Critical | Medium | MVP |
| [x] | [DB-008](02-domain-infrastructure.md#x-db-008-apply-migrations-on-startup-dev-and-single-instance-production) | Apply migrations on startup (dev and single-instance production) | High | Easy | MVP |
| [x] | [DB-009](02-domain-infrastructure.md#x-db-009-indexes-for-the-real-queries) | Indexes for the real queries | Medium | Hard | MVP |
| [x] | [DB-010](02-domain-infrastructure.md#x-db-010-optimistic-concurrency) | Optimistic concurrency | Medium | Medium | MVP |
| [ ] | [DB-011](02-domain-infrastructure.md#--db-011-development-seed-data) | Development seed data | Medium | Medium | MVP |

**Phase 5: Authentication and authorization**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [AUTH-001](03-auth-application-api.md#x-auth-001-aspnet-core-identity-for-users) | ASP.NET Core Identity for users | Critical | Medium | MVP |
| [x] | [AUTH-002](03-auth-application-api.md#x-auth-002-password-user-and-lockout-policy) | Password, user and lockout policy | Critical | Easy | MVP |
| [x] | [AUTH-003](03-auth-application-api.md#x-auth-003-jwt-settings-with-startup-validation) | JWT settings with startup validation | Critical | Easy | MVP |
| [x] | [AUTH-004](03-auth-application-api.md#x-auth-004-access-token-generation) | Access token generation | Critical | Medium | MVP |
| [x] | [AUTH-005](03-auth-application-api.md#x-auth-005-token-validation-authentication-middleware) | Token validation (authentication middleware) | Critical | Medium | MVP |
| [x] | [AUTH-006](03-auth-application-api.md#x-auth-006-register-endpoint) | Register endpoint | Critical | Medium | MVP |
| [x] | [AUTH-007](03-auth-application-api.md#x-auth-007-login-endpoint) | Login endpoint | Critical | Medium | MVP |
| [x] | [AUTH-008](03-auth-application-api.md#x-auth-008-current-user-identification) | Current user identification | Critical | Easy | MVP |
| [x] | [AUTH-009](03-auth-application-api.md#x-auth-009-authorization-policy-authenticated-by-default) | Authorization policy: authenticated by default | Critical | Easy | MVP |
| [x] | [AUTH-010](03-auth-application-api.md#x-auth-010-user-specific-data-access-data-isolation) | User-specific data access (data isolation) | Critical | Medium | MVP |
| [x] | [AUTH-011](03-auth-application-api.md#x-auth-011-401-and-403-responses-as-problem-details) | 401 and 403 responses as problem details | High | Easy | MVP |
| [x] | [AUTH-012](03-auth-application-api.md#x-auth-012-rate-limiting-on-sign-in) | Rate limiting on sign-in | High | Medium | MVP |
| [x] | [AUTH-013](03-auth-application-api.md#x-auth-013-bearer-authentication-in-swagger) | Bearer authentication in Swagger | Medium | Medium | MVP |
| [ ] | [AUTH-014](03-auth-application-api.md#--auth-014-logout-and-token-revocation-strategy) | Logout and token revocation strategy | Medium | Medium | MVP |
| [ ] | [AUTH-015](03-auth-application-api.md#--auth-015-refresh-tokens) | Refresh tokens | Low | Hard | Optional |
| [ ] | [AUTH-016](03-auth-application-api.md#--auth-016-roles-and-an-admin-policy) | Roles and an admin policy | Low | Medium | Optional |

**Phase 6: Application layer and business logic**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [APP-001](03-auth-application-api.md#x-app-001-organise-by-feature) | Organise by feature | Medium | Easy | MVP |
| [x] | [APP-002](03-auth-application-api.md#x-app-002-dtos-as-records) | DTOs as records | Critical | Easy | MVP |
| [x] | [APP-003](03-auth-application-api.md#x-app-003-dto-mapping) | DTO mapping | High | Easy | MVP |
| [x] | [APP-004](03-auth-application-api.md#x-app-004-fluentvalidation-for-requests) | FluentValidation for requests | Critical | Easy | MVP |
| [x] | [APP-005](03-auth-application-api.md#x-app-005-application-exceptions) | Application exceptions | Critical | Easy | MVP |
| [x] | [APP-006](03-auth-application-api.md#x-app-006-paging-and-search-helpers) | Paging and search helpers | High | Medium | MVP |
| [x] | [APP-007](03-auth-application-api.md#x-app-007-companyservice) | `CompanyService` | Critical | Medium | MVP |
| [x] | [APP-008](03-auth-application-api.md#x-app-008-jobapplicationservice) | `JobApplicationService` | Critical | Hard | MVP |
| [x] | [APP-009](03-auth-application-api.md#x-app-009-interviewservice-and-interviewqueryservice) | `InterviewService` and `InterviewQueryService` | Critical | Medium | MVP |
| [x] | [APP-010](03-auth-application-api.md#x-app-010-applicationnoteservice) | `ApplicationNoteService` | High | Easy | MVP |
| [x] | [APP-011](03-auth-application-api.md#x-app-011-dashboardservice) | `DashboardService` | High | Hard | MVP |
| [ ] | [APP-012](03-auth-application-api.md#--app-012-profileservice) | `ProfileService` | High | Medium | MVP |
| [x] | [APP-013](03-auth-application-api.md#x-app-013-async-all-the-way-with-cancellation-tokens) | Async all the way, with cancellation tokens | High | Easy | MVP |

**Phase 7: MVC controllers and API endpoints**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [API-001](03-auth-application-api.md#x-api-001-controller-conventions) | Controller conventions | High | Easy | MVP |
| [x] | [API-002](03-auth-application-api.md#x-api-002-json-options) | JSON options | High | Easy | MVP |
| [x] | [API-003](03-auth-application-api.md#x-api-003-correct-status-codes-and-location-headers) | Correct status codes and `Location` headers | High | Easy | MVP |
| [x] | [API-004](03-auth-application-api.md#x-api-004-openapi-document-and-swagger-ui) | OpenAPI document and Swagger UI | High | Easy | MVP |
| [x] | [API-005](03-auth-application-api.md#x-api-005-health-check-endpoints) | Health check endpoints | High | Easy | MVP |
| [x] | [API-006](03-auth-application-api.md#x-api-006-sample-requests-file) | Sample requests file | Low | Easy | MVP |
| [ ] | [API-007](03-auth-application-api.md#--api-007-cors-configuration) | CORS configuration | Medium | Easy | MVP |
| [ ] | [API-008](03-auth-application-api.md#--api-008-api-versioning) | API versioning | Low | Medium | Optional |

**B. User profile**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [ ] | [PROF-001](04-features.md#--prof-001-get-the-current-users-profile) | Get the current user's profile | High | Easy | MVP |
| [ ] | [PROF-002](04-features.md#--prof-002-update-the-profile) | Update the profile | Medium | Easy | MVP |
| [ ] | [PROF-003](04-features.md#--prof-003-change-email) | Change email | Medium | Medium | MVP |
| [ ] | [PROF-004](04-features.md#--prof-004-change-password) | Change password | High | Easy | MVP |
| [ ] | [PROF-005](04-features.md#--prof-005-user-preferences) | User preferences | Low | Medium | Optional |
| [ ] | [PROF-006](04-features.md#--prof-006-delete-account) | Delete account | Medium | Easy | MVP |

**C. Company management**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [COMP-001](04-features.md#x-comp-001-create-a-company) | Create a company | Critical | Easy | MVP |
| [x] | [COMP-002](04-features.md#x-comp-002-prevent-duplicate-companies) | Prevent duplicate companies | High | Medium | MVP |
| [x] | [COMP-003](04-features.md#x-comp-003-get-all-companies-paged) | Get all companies (paged) | Critical | Easy | MVP |
| [x] | [COMP-004](04-features.md#x-comp-004-search-and-filter-companies) | Search and filter companies | Medium | Easy | MVP |
| [x] | [COMP-005](04-features.md#x-comp-005-sort-companies) | Sort companies | Medium | Easy | MVP |
| [x] | [COMP-006](04-features.md#x-comp-006-get-a-company-by-id) | Get a company by id | Critical | Easy | MVP |
| [x] | [COMP-007](04-features.md#x-comp-007-update-a-company) | Update a company | High | Easy | MVP |
| [x] | [COMP-008](04-features.md#x-comp-008-delete-a-company) | Delete a company | High | Easy | MVP |

**D. Job application management**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [JOB-001](04-features.md#x-job-001-create-an-application) | Create an application | Critical | Medium | MVP |
| [x] | [JOB-002](04-features.md#x-job-002-track-job-title-salary-url-and-submission-date) | Track job title, salary, URL and submission date | Critical | Easy | MVP |
| [ ] | [JOB-003](04-features.md#--job-003-job-description-field) | Job description field | Medium | Easy | MVP |
| [x] | [JOB-004](04-features.md#x-job-004-get-all-applications-paged) | Get all applications (paged) | Critical | Medium | MVP |
| [x] | [JOB-005](04-features.md#x-job-005-get-an-application-by-id) | Get an application by id | Critical | Easy | MVP |
| [x] | [JOB-006](04-features.md#x-job-006-update-an-application) | Update an application | High | Medium | MVP |
| [x] | [JOB-007](04-features.md#x-job-007-search-applications) | Search applications | High | Medium | MVP |
| [x] | [JOB-008](04-features.md#x-job-008-filter-by-status) | Filter by status | High | Easy | MVP |
| [x] | [JOB-009](04-features.md#x-job-009-filter-by-company) | Filter by company | High | Easy | MVP |
| [x] | [JOB-010](04-features.md#x-job-010-filter-by-employment-type-and-work-mode) | Filter by employment type and work mode | Medium | Easy | MVP |
| [ ] | [JOB-011](04-features.md#--job-011-filter-by-location) | Filter by location | Medium | Easy | MVP |
| [x] | [JOB-012](04-features.md#x-job-012-filter-by-date) | Filter by date | Medium | Easy | MVP |
| [x] | [JOB-013](04-features.md#x-job-013-sort-and-paginate-applications) | Sort and paginate applications | High | Medium | MVP |
| [x] | [JOB-014](04-features.md#x-job-014-delete-an-application) | Delete an application | High | Easy | MVP |

**E. Application status management**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [STAT-001](04-features.md#x-stat-001-change-status-endpoint) | Change status endpoint | Critical | Medium | MVP |
| [x] | [STAT-002](04-features.md#x-stat-002-status-history-with-timestamps) | Status history with timestamps | High | Easy | MVP |
| [x] | [STAT-003](04-features.md#x-stat-003-side-effects-of-status-changes) | Side effects of status changes | High | Medium | MVP |
| [x] | [STAT-004](04-features.md#x-stat-004-allowed-next-statuses-in-responses) | Allowed next statuses in responses | Medium | Easy | MVP |

**F. Interview management**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [INT-001](04-features.md#x-int-001-schedule-an-interview) | Schedule an interview | Critical | Medium | MVP |
| [x] | [INT-002](04-features.md#x-int-002-list-and-get-interviews-of-an-application) | List and get interviews of an application | High | Easy | MVP |
| [x] | [INT-003](04-features.md#x-int-003-update-or-reschedule-an-interview) | Update or reschedule an interview | High | Easy | MVP |
| [x] | [INT-004](04-features.md#x-int-004-record-the-result-and-cancel) | Record the result (and cancel) | High | Easy | MVP |
| [x] | [INT-005](04-features.md#x-int-005-delete-an-interview) | Delete an interview | Medium | Easy | MVP |
| [ ] | [INT-006](04-features.md#--int-006-separate-meeting-link-and-feedback-fields) | Separate meeting link and feedback fields | Low | Easy | Optional |
| [x] | [INT-007](04-features.md#x-int-007-upcoming-interviews-and-cross-application-queries) | Upcoming interviews and cross-application queries | High | Medium | MVP |

**G. Notes management**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [NOTE-001](04-features.md#x-note-001-create-a-note) | Create a note | High | Easy | MVP |
| [x] | [NOTE-002](04-features.md#x-note-002-list-and-get-notes) | List and get notes | High | Easy | MVP |
| [x] | [NOTE-003](04-features.md#x-note-003-update-a-note) | Update a note | Medium | Easy | MVP |
| [x] | [NOTE-004](04-features.md#x-note-004-delete-a-note) | Delete a note | Medium | Easy | MVP |

**H. Dashboard and statistics**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [DASH-001](04-features.md#x-dash-001-totals-and-applications-by-status) | Totals and applications by status | High | Medium | MVP |
| [x] | [DASH-002](04-features.md#x-dash-002-upcoming-interviews-on-the-dashboard) | Upcoming interviews on the dashboard | High | Easy | MVP |
| [x] | [DASH-003](04-features.md#x-dash-003-monthly-application-statistics) | Monthly application statistics | Medium | Medium | MVP |
| [x] | [DASH-004](04-features.md#x-dash-004-offer-rate-and-conversion-funnel) | Offer rate and conversion funnel | Medium | Medium | MVP |
| [ ] | [DASH-005](04-features.md#--dash-005-interview-success-rate) | Interview success rate | Medium | Easy | MVP |
| [ ] | [DASH-006](04-features.md#--dash-006-applications-by-company) | Applications by company | Medium | Easy | MVP |
| [ ] | [DASH-007](04-features.md#--dash-007-activity-trends) | Activity trends | Low | Medium | Optional |

**Phase 9: Validation and error handling**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [VAL-001](05-validation-testing.md#x-val-001-validators-for-every-request) | Validators for every request | Critical | Easy | MVP |
| [x] | [VAL-002](05-validation-testing.md#x-val-002-validation-errors-keyed-by-json-field) | Validation errors keyed by JSON field | High | Easy | MVP |
| [x] | [VAL-003](05-validation-testing.md#x-val-003-global-exception-handling) | Global exception handling | Critical | Medium | MVP |
| [x] | [VAL-004](05-validation-testing.md#x-val-004-framework-errors-in-the-same-format) | Framework errors in the same format | High | Medium | MVP |
| [x] | [VAL-005](05-validation-testing.md#x-val-005-409-versus-422) | 409 versus 422 | Medium | Easy | MVP |
| [x] | [VAL-006](05-validation-testing.md#x-val-006-concurrency-conflicts--409) | Concurrency conflicts → 409 | Medium | Easy | MVP |
| [x] | [VAL-007](05-validation-testing.md#x-val-007-consistent-response-format-decision) | Consistent response format (decision) | Medium | Easy | MVP |
| [ ] | [VAL-008](05-validation-testing.md#--val-008-structured-logging) | Structured logging | Medium | Medium | MVP |
| [x] | [VAL-009](05-validation-testing.md#x-val-009-trace-ids-in-errors) | Trace ids in errors | Medium | Easy | MVP |

**Phase 10: Unit and integration testing**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [TEST-001](05-validation-testing.md#x-test-001-domain-unit-tests-business-rules) | Domain unit tests (business rules) | Critical | Easy | MVP |
| [x] | [TEST-002](05-validation-testing.md#x-test-002-status-transition-matrix-test) | Status transition matrix test | High | Easy | MVP |
| [x] | [TEST-003](05-validation-testing.md#x-test-003-validator-tests) | Validator tests | High | Easy | MVP |
| [x] | [TEST-004](05-validation-testing.md#x-test-004-application-service-tests) | Application service tests | Critical | Medium | MVP |
| [x] | [TEST-005](05-validation-testing.md#x-test-005-integration-test-infrastructure) | Integration test infrastructure | Critical | Hard | MVP |
| [x] | [TEST-006](05-validation-testing.md#x-test-006-endpoint-controller-integration-tests-per-feature) | Endpoint (controller) integration tests per feature | Critical | Medium | MVP |
| [x] | [TEST-007](05-validation-testing.md#x-test-007-authentication-tests) | Authentication tests | Critical | Medium | MVP |
| [x] | [TEST-008](05-validation-testing.md#x-test-008-authorization-coverage-test) | Authorization coverage test | High | Medium | MVP |
| [x] | [TEST-009](05-validation-testing.md#x-test-009-user-data-isolation-tests) | User data isolation tests | Critical | Medium | MVP |
| [x] | [TEST-010](05-validation-testing.md#x-test-010-validation-and-error-handling-tests) | Validation and error-handling tests | High | Medium | MVP |
| [x] | [TEST-011](05-validation-testing.md#x-test-011-database-tests) | Database tests | High | Medium | MVP |
| [x] | [TEST-012](05-validation-testing.md#x-test-012-query-plan-tests) | Query plan tests | Low | Hard | Optional |
| [x] | [TEST-013](05-validation-testing.md#x-test-013-production-hosting-tests) | Production hosting tests | Medium | Medium | MVP |
| [ ] | [TEST-014](05-validation-testing.md#--test-014-run-the-postman-collection-end-to-end) | Run the Postman collection end to end | High | Easy | MVP |
| [ ] | [TEST-015](05-validation-testing.md#--test-015-code-coverage-report) | Code coverage report | Low | Easy | Optional |
| [ ] | [TEST-016](05-validation-testing.md#--test-016-tests-for-each-new-feature) | Tests for each new feature | High | Medium | MVP |

**Phase 11: Docker and deployment**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [DEP-001](06-deployment-docs.md#x-dep-001-dockerfile) | Dockerfile | Critical | Medium | MVP |
| [x] | [DEP-002](06-deployment-docs.md#x-dep-002-dockerignore) | `.dockerignore` | High | Easy | MVP |
| [x] | [DEP-003](06-deployment-docs.md#x-dep-003-docker-compose-for-local-development) | Docker Compose for local development | High | Easy | MVP |
| [x] | [DEP-004](06-deployment-docs.md#x-dep-004-production-compose-stack-with-a-postgresql-container) | Production Compose stack with a PostgreSQL container | Critical | Medium | MVP |
| [x] | [DEP-005](06-deployment-docs.md#x-dep-005-production-environment-configuration) | Production environment configuration | Critical | Easy | MVP |
| [x] | [DEP-006](06-deployment-docs.md#x-dep-006-https) | HTTPS | Critical | Medium | MVP |
| [x] | [DEP-007](06-deployment-docs.md#x-dep-007-reverse-proxy-awareness-hsts-and-https-redirection) | Reverse-proxy awareness, HSTS and HTTPS redirection | High | Medium | MVP |
| [ ] | [DEP-008](06-deployment-docs.md#--dep-008-production-database-migrations) | Production database migrations | Medium | Medium | Optional |
| [x] | [DEP-009](06-deployment-docs.md#x-dep-009-ci-pipeline) | CI pipeline | High | Easy | MVP |
| [x] | [DEP-010](06-deployment-docs.md#x-dep-010-publish-the-image) | Publish the image | Medium | Medium | MVP |
| [ ] | [DEP-011](06-deployment-docs.md#--dep-011-provision-a-server-and-a-domain) | Provision a server and a domain | Critical | Medium | MVP |
| [ ] | [DEP-012](06-deployment-docs.md#--dep-012-deploy-the-api) | Deploy the API | Critical | Medium | MVP |
| [ ] | [DEP-013](06-deployment-docs.md#--dep-013-production-health-monitoring) | Production health monitoring | Medium | Easy | MVP |
| [ ] | [DEP-014](06-deployment-docs.md#--dep-014-backups-and-restore-test) | Backups and restore test | Medium | Easy | MVP |
| [ ] | [DEP-015](06-deployment-docs.md#--dep-015-continuous-deployment) | Continuous deployment | Low | Medium | Optional |

**Phase 12: Documentation and final review**

| | Task | Title | Priority | Difficulty | Scope |
|---|---|---|---|---|---|
| [x] | [DOC-001](06-deployment-docs.md#x-doc-001-readme) | README | Critical | Medium | MVP |
| [x] | [DOC-002](06-deployment-docs.md#x-doc-002-architecture-and-request-flow-diagrams) | Architecture and request-flow diagrams | High | Easy | MVP |
| [x] | [DOC-003](06-deployment-docs.md#x-doc-003-database-erd) | Database ERD | High | Easy | MVP |
| [x] | [DOC-004](06-deployment-docs.md#x-doc-004-swagger-ui-screenshots) | Swagger UI screenshots | Medium | Easy | MVP |
| [x] | [DOC-005](06-deployment-docs.md#x-doc-005-postman-collection) | Postman collection | High | Medium | MVP |
| [x] | [DOC-006](06-deployment-docs.md#x-doc-006-openapi-descriptions) | OpenAPI descriptions | Medium | Easy | MVP |
| [ ] | [DOC-007](06-deployment-docs.md#--doc-007-commit-and-push-the-documentation) | Commit and push the documentation | High | Easy | MVP |
| [ ] | [DOC-008](06-deployment-docs.md#--doc-008-licence) | Licence | Low | Easy | MVP |
| [ ] | [DOC-009](06-deployment-docs.md#--doc-009-keep-docs-in-step-with-new-features) | Keep docs in step with new features | Medium | Easy | MVP |
| [ ] | [REV-001](06-deployment-docs.md#--rev-001-security-review) | Security review | Critical | Medium | MVP |
| [ ] | [REV-002](06-deployment-docs.md#--rev-002-code-review-and-clean-up) | Code review and clean-up | Medium | Easy | MVP |
| [ ] | [REV-003](06-deployment-docs.md#--rev-003-final-production-readiness-review) | Final production-readiness review | Critical | Easy | MVP |
<!-- master:end -->
