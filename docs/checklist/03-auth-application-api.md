# Part 3: Authentication, application layer and controllers (Phases 5–7)

[Index](README.md) · [Part 1](01-planning-setup.md) · [Part 2](02-domain-infrastructure.md) · **Part 3** · [Part 4](04-features.md) · [Part 5](05-validation-testing.md) · [Part 6](06-deployment-docs.md)

---

## Phase 5: Authentication and authorization

```http
POST /api/auth/register          { "email": "alex@example.com", "password": "Passw0rd-Demo" }
→ 201 { "accessToken": "eyJ…", "tokenType": "Bearer", "expiresAtUtc": "…", "user": { "id": "…", "email": "…" } }

POST /api/auth/login             { "email": "alex@example.com", "password": "Passw0rd-Demo" }
→ 200 (same shape) · 401 problem details "Invalid email or password." · 429 when rate limited

GET  /api/auth/me                Authorization: Bearer eyJ…
→ 200 { "id": "…", "email": "alex@example.com" } · 401 without a valid token
```

#### [x] AUTH-001: ASP.NET Core Identity for users

- **Description:** Identity stores users and hashes passwords; no roles are needed.
- **Steps:**
  1. `ApplicationUser : IdentityUser<Guid>` (+ `CreatedAtUtc`).
  2. `AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<ApplicationDbContext>()`. Use `AddIdentityCore`,
     not `AddIdentity`, which adds cookie authentication you don't want in a JWT API.
  3. Rename Identity tables to snake_case (`users`, `user_claims`, …) and drop the unused role tables.
  4. Migration `AddIdentityAndOwnership`.
- **Where:** `Infrastructure/Identity/ApplicationUser.cs`, `Persistence/Configurations/IdentityConfigurations.cs`.
- **Depends on:** DB-001.
- **Acceptance criteria:** users are stored in `users`; passwords only as `password_hash` (PBKDF2 by Identity).
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-002: Password, user and lockout policy

- **Description:** Sensible password rules and protection against password guessing.
- **Steps:** `options.Password` (≥ 8 chars, digit, lower, upper); `options.User.RequireUniqueEmail = true`;
  `options.Lockout` (5 failures → 5 minutes, also for new users).
- **Where:** `Infrastructure/DependencyInjection.cs`.
- **Depends on:** AUTH-001.
- **Acceptance criteria:** weak passwords → 400 with field errors; the 6th wrong password in a row → 401 even with
  the right password until the lockout ends.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-003: JWT settings with startup validation

- **Description:** Strongly typed settings that fail fast when misconfigured.
- **Steps:**
  1. `JwtOptions { Issuer, Audience, SigningKey, AccessTokenLifetimeMinutes }` bound from `Jwt`.
  2. `AddOptions<JwtOptions>().Bind(...).ValidateDataAnnotations().Validate(key ≥ 32 bytes).ValidateOnStart()`.
  3. Signing key from user secrets / environment, never committed (dev key only in `appsettings.Development.json`).
- **Where:** `Infrastructure/Identity/JwtOptions.cs`, `Infrastructure/DependencyInjection.cs`.
- **Depends on:** SOL-005.
- **Acceptance criteria:** starting without a key (or with a short one) fails with a clear message.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-004: Access token generation

- **Description:** Issue signed JWTs after register and login.
- **Steps:**
  1. `IAccessTokenService` (Application) implemented by `JwtAccessTokenService` (Infrastructure).
  2. Claims: `sub` = user id, `email`, `jti`; `iat`/`exp` from `TimeProvider`.
  3. Sign with HMAC-SHA256 (`JsonWebTokenHandler`).
- **Where:** `Application/Common/Interfaces/IAccessTokenService.cs`, `Infrastructure/Identity/JwtAccessTokenService.cs`.
- **Depends on:** AUTH-003.
- **Acceptance criteria:** decoded tokens have the expected claims and expiry.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-005: Token validation (authentication middleware)

- **Description:** Validate incoming bearer tokens with the same settings they're issued with.
- **Steps:**
  1. `AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer()`.
  2. Configure `TokenValidationParameters` from `JwtOptions`: issuer, audience, lifetime, signing key, small clock skew,
     `ValidAlgorithms = [HmacSha256]` (rejects `alg: none`).
  3. `MapInboundClaims = false`, so `sub` stays `sub`.
  4. `OnTokenValidated`: fail tokens whose `sub` isn't a GUID.
  5. `app.UseAuthentication(); app.UseAuthorization();` in that order.
- **Where:** `API/Authentication/AuthenticationExtensions.cs`, `API/Program.cs`.
- **Depends on:** AUTH-004.
- **Acceptance criteria:** expired, tampered, wrong-issuer/audience, unsigned and `sub`-less tokens all get 401
  (TEST-007).
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-006: Register endpoint

- **Description:** `POST /api/auth/register` creates a user and returns a token.
- **Steps:**
  1. `RegisterRequest(Email, Password)` + validator (email format, length).
  2. `AuthService.RegisterAsync`: create through `IIdentityService` (wraps `UserManager`); map Identity errors
     (duplicate email → 409, password rules → 400).
  3. Return 201 with `AuthResponse`.
- **Where:** `Application/Auth/`, `Infrastructure/Identity/IdentityService.cs`, `API/Controllers/AuthController.cs`.
- **Depends on:** AUTH-001, AUTH-004, APP-004.
- **Acceptance criteria:** see the HTTP example above; duplicate email (any case) → 409.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-007: Login endpoint

- **Description:** `POST /api/auth/login` checks the password and returns a token.
- **Steps:**
  1. `IIdentityService.CheckPasswordAsync` using `UserManager` with lockout (`AccessFailedAsync`, `IsLockedOutAsync`).
  2. The same 401 message for unknown email, wrong password and locked account (no account enumeration).
- **Where:** `Application/Auth/AuthService.cs`, `Infrastructure/Identity/IdentityService.cs`.
- **Depends on:** AUTH-002, AUTH-004.
- **Acceptance criteria:** the 401 bodies for unknown email and wrong password are identical.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-008: Current user identification

- **Description:** Services need the caller's id without depending on ASP.NET Core.
- **Steps:** `ICurrentUser { Guid? UserId }` in Application; `HttpContextCurrentUser` in API reads the `sub` claim via
  `IHttpContextAccessor`; register scoped.
- **Where:** `Application/Common/Interfaces/ICurrentUser.cs`, `API/Authentication/HttpContextCurrentUser.cs`.
- **Depends on:** AUTH-005.
- **Acceptance criteria:** services and the DbContext get the id from `ICurrentUser` only.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-009: Authorization policy: authenticated by default

- **Description:** Secure by default: an endpoint someone forgets to annotate is still protected.
- **Steps:**
  1. `AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())`.
  2. `[AllowAnonymous]` only on register, login and health checks.
- **Where:** `API/Authentication/AuthenticationExtensions.cs`.
- **Depends on:** AUTH-005.
- **Acceptance criteria:** `AuthorizationCoverageTests` (TEST-008) finds every endpoint and gets 401 without a token,
  except the four anonymous ones.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-010: User-specific data access (data isolation)

- **Description:** A user can only ever read or change their own data.
- **Steps:**
  1. `OwnerId` on Company and JobApplication; services set it on create.
  2. Global query filters in `ApplicationDbContext`: `OwnerId == currentUserId` (matches nothing without a user).
  3. Children (interviews, notes, history) are only reached through their application.
  4. Another user's id → 404, never 403 (don't reveal that the id exists).
  5. Composite FK so an application can't reference another user's company (DB-004).
- **Where:** `Infrastructure/Persistence/ApplicationDbContext.cs`, every service.
- **Depends on:** AUTH-008, DB-004.
- **Acceptance criteria:** `OwnershipEndpointsTests` (TEST-009): user B gets 404 for every one of user A's
  resources, on every verb.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-011: 401 and 403 responses as problem details

- **Description:** Authentication failures return the same error format as everything else.
- **Steps:**
  1. `AddProblemDetails()` + `UseStatusCodePages()` turn bare 401/403/404/405 into problem details.
  2. `UnauthorizedException` from services → 401 in the exception handler.
  3. 403 is reserved for "authenticated but not allowed"; this API has no roles, so ownership failures are 404
     (AUTH-010). Add 403 when you add roles or admin features (AUTH-016).
- **Where:** `API/Program.cs`, `API/Infrastructure/GlobalExceptionHandler.cs`.
- **Depends on:** VAL-003.
- **Acceptance criteria:** a request without a token returns `application/problem+json` with `status: 401`.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-012: Rate limiting on sign-in

- **Description:** Lockout protects one account; a rate limit protects the server from guessing across many.
- **Steps:**
  1. `AddRateLimiter` with a fixed-window policy per client IP (default 10/minute, configurable, 0 = off).
  2. `[EnableRateLimiting("auth")]` on register and login; `app.UseRateLimiter()`.
  3. 429 problem details with `Retry-After`.
  4. Behind a proxy, use forwarded headers so the limit sees the real client IP (DEP-007).
- **Where:** `API/Infrastructure/ProductionHosting.cs`, `AuthController.cs`.
- **Depends on:** AUTH-006, AUTH-007.
- **Acceptance criteria:** `ProductionHostingTests.SignIn_IsRateLimitedPerClientIp`.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-013: Bearer authentication in Swagger

- **Description:** Swagger UI's *Authorize* button sends the token.
- **Steps:** an OpenAPI document transformer adds a `Bearer` http security scheme; an operation transformer marks
  only protected operations as requiring it.
- **Where:** `API/Authentication/BearerSecurityTransformers.cs`.
- **Depends on:** API-005.
- **Acceptance criteria:** protected operations show a padlock; register and login don't (`OpenApiDocumentTests`).
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] AUTH-014: Logout and token revocation strategy

- **Description:** JWTs are stateless: "logout" can't delete a token the client holds. Choose and document a strategy.
- **Steps:**
  1. **MVP (document it):** short-lived access tokens (≤ 15–60 min); logout is client-side (discard the token).
     Write this in the README's Authentication section.
  2. **Revoke all sessions:** add `POST /api/auth/logout-all` that calls `UserManager.UpdateSecurityStampAsync`;
     put the security stamp in the token as a claim and, in `OnTokenValidated`, reject tokens whose stamp differs
     (cache the lookup briefly to avoid a DB hit per request). Also call it on password change (PROF-004).
  3. **Optional:** refresh tokens (AUTH-015), where logout revokes the refresh token.
- **Where:** `Application/Auth/`, `API/Authentication/AuthenticationExtensions.cs`, `Infrastructure/Identity/`.
- **Depends on:** AUTH-005, PROF-004.
- **Acceptance criteria:** after `logout-all`, previously issued tokens get 401; the README states the strategy.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP (step 1) / Optional (steps 2–3)
- **In this repo:** done (steps 1 and 3): 15-minute access tokens, logout revokes the refresh-token session, and the
  README's Authentication section states the strategy and its limits. Step 2 (`logout-all` via the security stamp)
  is not built; it's optional.

#### [x] AUTH-015: Refresh tokens

- **Description:** Long sessions without long-lived access tokens.
- **Steps:**
  1. `refresh_tokens` table: user id, **hash** of the token (never the raw value), expiry, created/revoked times,
     `replaced_by` (rotation).
  2. Login returns an access token + refresh token (random 32+ bytes).
  3. `POST /api/auth/refresh`: validate, rotate (revoke old, issue new), detect reuse of a revoked token → revoke the
     whole family.
  4. `POST /api/auth/logout` revokes the refresh token.
  5. Tests for rotation, expiry, reuse detection.
- **Where:** new entity in Infrastructure/Identity, `AuthService`, `AuthController`.
- **Depends on:** AUTH-007, AUTH-014.
- **Acceptance criteria:** a refresh token works once; reusing it revokes the session.
- **Priority:** Low · **Difficulty:** Hard · **Scope:** Optional
- **In this repo:** done: `refresh_tokens` table storing SHA-256 hashes, rotation with token families, reuse detection
  (with a 10-second grace window for concurrent tabs), delivered in an HttpOnly SameSite=Strict cookie; covered by
  `RefreshTokenEndpointsTests` and `AuthServiceTests`.

#### [ ] AUTH-016: Roles and an admin policy

- **Description:** Only if you add admin features (e.g. listing users). Adds real 403 responses.
- **Steps:** add Identity roles, a `role` claim in the token, `AddPolicy("Admin", p => p.RequireRole("Admin"))`,
  `[Authorize(Policy = "Admin")]`; tests for 403.
- **Where:** Infrastructure/Identity, API.
- **Depends on:** AUTH-009.
- **Acceptance criteria:** a normal user gets 403 on admin endpoints.
- **Priority:** Low · **Difficulty:** Medium · **Scope:** Optional
- **In this repo:** not started (not needed for this API).

---

## Phase 6: Application layer and business logic

Services orchestrate: load the aggregate (scoped to the current user), call domain methods, save, map to DTOs.
They contain no HTTP concerns.

#### [x] APP-001: Organise by feature

- **Description:** One folder per feature with its DTOs, validators and service, rather than global `DTOs/` and
  `Services/` folders.
- **Steps:** `Application/Companies/`, `JobApplications/`, `Interviews/`, `Notes/`, `Dashboard/`, `Auth/`; shared code
  in `Common/` (`Exceptions`, `Interfaces`, `Models`, `Validation`).
- **Where:** `src/JobTracker.Application/`.
- **Depends on:** SOL-001.
- **Acceptance criteria:** everything for a feature is in one folder.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done. (Your brief also lists a `Features` folder, which is the same idea; MediatR/CQRS isn't needed
  at this size.)

#### [x] APP-002: DTOs as records

- **Description:** Request and response contracts separate from entities, so the API never exposes domain objects.
- **Steps:** `sealed record CreateCompanyRequest(...)`, `CompanyDto(...)`, etc.; responses include what clients need
  (e.g. company name on an application, `allowedNextStatuses`).
- **Where:** `Application/*/…Dtos.cs`.
- **Depends on:** APP-001.
- **Acceptance criteria:** no controller returns an entity.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-003: DTO mapping

- **Description:** Map entities to DTOs.
- **Steps:** hand-written mapping (static `ToDto` methods, or `Select` projections in queries so only needed columns
  are read). No AutoMapper: it hides bugs and the mappings here are small.
- **Where:** each service.
- **Depends on:** APP-002.
- **Acceptance criteria:** list queries project in SQL (`Select` before `ToListAsync`).
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-004: FluentValidation for requests

- **Description:** Validate input shape before it reaches the domain.
- **Steps:**
  1. `AbstractValidator<T>` per request; shared rules in `ValidationRules` (URL, currency, lengths).
  2. `AddValidatorsFromAssembly`.
  3. Services call `ValidateAndThrowAsync` (explicit and testable; FluentValidation's automatic MVC integration is
     deprecated).
- **Where:** `Application/*/…Validators.cs`, `Application/Common/Validation/ValidationRules.cs`.
- **Depends on:** APP-002.
- **Acceptance criteria:** invalid requests → 400 with field errors (VAL-002).
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-005: Application exceptions

- **Description:** Exceptions services throw for not found, conflict and unauthorized.
- **Steps:** `NotFoundException(entity, id)` → 404, `ConflictException` → 409, `UnauthorizedException` → 401.
- **Where:** `Application/Common/Exceptions/`.
- **Depends on:** APP-001.
- **Acceptance criteria:** mapped by VAL-003.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-006: Paging and search helpers

- **Description:** Shared models for paged lists and safe search.
- **Steps:**
  1. `PagedResult<T>` with `items, page, pageSize, totalCount, totalPages, hasNextPage, hasPreviousPage`.
  2. Paging validation (page ≥ 1, 1 ≤ pageSize ≤ 100).
  3. `SearchPattern.Contains(term)` escaping `%`, `_`, `\` for `LIKE`.
  4. Every sort ends with the id, so pages never repeat or skip rows.
- **Where:** `Application/Common/Models/`.
- **Depends on:** APP-001.
- **Acceptance criteria:** searching for `%` matches a literal percent sign.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-007: `CompanyService`

- **Description:** Create, list, get, update, delete companies (details in COMP-001…008).
- **Where:** `Application/Companies/CompanyService.cs`.
- **Depends on:** APP-002…APP-006, AUTH-010.
- **Acceptance criteria:** `CompanyServiceTests` pass.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-008: `JobApplicationService`

- **Description:** Applications, status changes and history (JOB-…, STAT-…).
- **Where:** `Application/JobApplications/JobApplicationService.cs`.
- **Depends on:** APP-007, DOM-006, DOM-007.
- **Acceptance criteria:** `JobApplicationServiceTests` pass.
- **Priority:** Critical · **Difficulty:** Hard · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-009: `InterviewService` and `InterviewQueryService`

- **Description:** Interviews of one application, plus cross-application and upcoming queries (INT-…).
- **Where:** `Application/Interviews/InterviewService.cs`, `InterviewQueries.cs`.
- **Depends on:** APP-008, DOM-009.
- **Acceptance criteria:** `InterviewServiceTests`, `DashboardAndInterviewQueryTests` pass.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-010: `ApplicationNoteService`

- **Description:** The note log (NOTE-…).
- **Where:** `Application/Notes/ApplicationNoteService.cs`.
- **Depends on:** APP-008, DOM-010.
- **Acceptance criteria:** `ApplicationNoteServiceTests` pass.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] APP-011: `DashboardService`

- **Description:** Statistics computed in the database (DASH-…).
- **Where:** `Application/Dashboard/DashboardService.cs`.
- **Depends on:** APP-008, APP-009.
- **Acceptance criteria:** exact figures checked in `DashboardAndInterviewQueryTests`.
- **Priority:** High · **Difficulty:** Hard · **Scope:** MVP
- **In this repo:** done.

#### [ ] APP-012: `ProfileService`

- **Description:** Profile and account management (PROF-001…006).
- **Where:** `Application/Profile/` (new), using `IIdentityService`.
- **Depends on:** AUTH-008.
- **Acceptance criteria:** see PROF tasks.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** not started.

#### [x] APP-013: Async all the way, with cancellation tokens

- **Description:** Every I/O call is async and cancellable.
- **Steps:** every service method takes `CancellationToken cancellationToken = default` and passes it to EF Core
  (`ToListAsync(ct)`, `SaveChangesAsync(ct)`); controllers accept a `CancellationToken` parameter (bound to
  `HttpContext.RequestAborted`); no `.Result` or `.Wait()`.
- **Where:** all services and controllers.
- **Depends on:** APP-007.
- **Acceptance criteria:** `grep -E "\.Result\b|\.Wait\(\)" src` finds nothing.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

---

## Phase 7: MVC controllers and API endpoints

Controllers are thin: bind, call one service method, return the result. No business logic, no `DbContext`.

#### [x] API-001: Controller conventions

- **Description:** Consistent controllers.
- **Steps:** `[ApiController]`, `[Route("api/…")]`, `[Produces("application/json")]`, `sealed` with a primary
  constructor injecting the service; `[ProducesResponseType]` for every status the action can return; XML-doc
  `<summary>`/`<remarks>` for Swagger.
- **Where:** `API/Controllers/`.
- **Depends on:** APP-007.
- **Acceptance criteria:** each action body is one or two lines.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] API-002: JSON options

- **Description:** Enums as strings, in both MVC and the OpenAPI generator.
- **Steps:** `AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))` and the same
  in `ConfigureHttpJsonOptions`.
- **Where:** `API/Program.cs`.
- **Depends on:** SOL-001.
- **Acceptance criteria:** responses show `"status": "Applied"`; Swagger lists enum names.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] API-003: Correct status codes and `Location` headers

- **Description:** REST semantics.
- **Steps:** create → `CreatedAtAction(nameof(Get), new { id }, dto)` (201 + `Location`); delete → `NoContent()` (204);
  actions (`/status`, `/outcome`) → 200 with the updated resource.
- **Where:** `API/Controllers/`.
- **Depends on:** API-001.
- **Acceptance criteria:** integration tests check status codes and `Location`.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] API-004: OpenAPI document and Swagger UI

- **Description:** Interactive documentation.
- **Steps:**
  1. `AddOpenApi()` (Microsoft.AspNetCore.OpenApi) + `MapOpenApi()`; Swagger UI from `Swashbuckle.AspNetCore.SwaggerUI`
     pointing at `/openapi/v1.json`.
  2. Enabled in Development, and elsewhere with `OpenApi:Enabled=true`; `/` redirects to `/swagger`.
  3. Deep linking for shareable operation links.
  4. Enable `<GenerateDocumentationFile>` so XML comments appear in the document (check they do).
- **Where:** `API/Program.cs`.
- **Depends on:** API-001.
- **Acceptance criteria:** every endpoint appears with request/response schemas.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] API-005: Health check endpoints

- **Description:** For Docker, the proxy and uptime monitors.
- **Steps:** `AddHealthChecks().AddDbContextCheck<ApplicationDbContext>(tags: ["ready"])`; `/health/live` (no checks:
  the process is up) and `/health/ready` (database reachable); both `AllowAnonymous`.
- **Where:** `Infrastructure/DependencyInjection.cs`, `API/Program.cs`.
- **Depends on:** DB-001.
- **Acceptance criteria:** `/health/ready` → 503 when the database is down.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] API-006: Sample requests file

- **Description:** Requests runnable from the IDE.
- **Where:** `API/JobTracker.API.http`.
- **Depends on:** API-001.
- **Acceptance criteria:** covers every endpoint.
- **Priority:** Low · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] API-007: CORS configuration

- **Description:** Needed as soon as a browser front end on another origin calls the API. Not needed for Postman,
  Swagger (same origin) or server-to-server calls.
- **Steps:**
  1. `Cors:AllowedOrigins` setting (array; empty by default).
  2. `AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()))`. Bearer tokens
     travel in a header, so no `AllowCredentials`; never combine `AllowAnyOrigin` with credentials.
  3. `app.UseCors()` after routing, before authentication.
  4. Add `CORS_ALLOWED_ORIGINS` to `deploy/.env.example` and the README's environment variables table.
  5. Test: a preflight `OPTIONS` from an allowed origin gets `Access-Control-Allow-Origin`; another origin doesn't.
- **Where:** `API/Program.cs` (or `API/Infrastructure/ProductionHosting.cs`), settings, docs.
- **Depends on:** API-001.
- **Acceptance criteria:** the preflight tests pass; with no origins configured, no CORS headers are sent.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

#### [ ] API-008: API versioning

- **Description:** Lets you change contracts later without breaking clients.
- **Steps:** `Asp.Versioning.Mvc` with URL segment versioning (`/api/v1/...`), one OpenAPI document per version.
- **Where:** API.
- **Depends on:** API-001.
- **Acceptance criteria:** routes include the version; Swagger shows v1.
- **Priority:** Low · **Difficulty:** Medium · **Scope:** Optional
- **In this repo:** not started.
