# Part 4: Feature implementation (Phase 8)

[Index](README.md) · [Part 1](01-planning-setup.md) · [Part 2](02-domain-infrastructure.md) · [Part 3](03-auth-application-api.md) · **Part 4** · [Part 5](05-validation-testing.md) · [Part 6](06-deployment-docs.md)

Each feature task covers the whole slice: validator, service method, controller action, and tests (unit plus
integration). "Done when" always includes those tests passing.

---

## B. User profile

```http
GET    /api/profile                      → 200 { "id", "email", "displayName", "timeZone", "createdAtUtc" }
PUT    /api/profile                      { "displayName": "Alex", "timeZone": "Australia/Sydney" } → 200
PUT    /api/profile/email                { "newEmail": "…", "currentPassword": "…" } → 200 (new token)
PUT    /api/profile/password             { "currentPassword": "…", "newPassword": "…" } → 204
DELETE /api/profile                      { "currentPassword": "…" } → 204
```

#### [ ] PROF-001: Get the current user's profile

- **Description:** `/api/auth/me` exists and returns id and email. A profile adds the fields users can edit.
- **Steps:**
  1. Add `DisplayName` (≤ 100, optional) and `TimeZone` (IANA id, optional) to `ApplicationUser`; migration.
  2. `ProfileDto`; `ProfileService.GetAsync` via `IIdentityService`.
  3. `ProfileController` `[Route("api/profile")]` `GET`.
  4. Keep `/api/auth/me` (or make it an alias) so existing clients and the Postman collection keep working.
- **Where:** `Infrastructure/Identity/ApplicationUser.cs`, `Application/Profile/`, `API/Controllers/ProfileController.cs`.
- **Depends on:** APP-012, AUTH-008.
- **Acceptance criteria:** 200 with the profile; 401 without a token.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** partly: `GET /api/auth/me` returns id and email only.

#### [ ] PROF-002: Update the profile

- **Description:** Edit display name and time zone.
- **Steps:** `UpdateProfileRequest` + validator (time zone must exist: `TimeZoneInfo.TryFindSystemTimeZoneById`);
  `UserManager.UpdateAsync`.
- **Where:** as PROF-001.
- **Depends on:** PROF-001.
- **Acceptance criteria:** 200 with the new values; invalid time zone → 400 on `timeZone`.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

#### [ ] PROF-003: Change email

- **Description:** Email is also the user name, so it must stay unique and needs password confirmation.
- **Steps:**
  1. Require `currentPassword` (re-authentication for a sensitive change).
  2. `UserManager.SetEmailAsync` + `SetUserNameAsync` (without email confirmation, since this API sends no emails;
     document that).
  3. Duplicate email → 409; wrong password → 401 (count it toward lockout).
  4. Update the security stamp and return a new token (the old one carries the old email claim).
- **Where:** as PROF-001.
- **Depends on:** PROF-001, AUTH-007.
- **Acceptance criteria:** log in works with the new email only; duplicate → 409.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** not started.

#### [ ] PROF-004: Change password

- **Description:** Change the password with the current one.
- **Steps:** `UserManager.ChangePasswordAsync(user, current, new)`; map Identity errors to 400 (`newPassword`) and a wrong
  current password to 400 or 401; `UpdateSecurityStampAsync` (revokes other sessions once AUTH-014 step 2 exists).
- **Where:** as PROF-001.
- **Depends on:** PROF-001.
- **Acceptance criteria:** old password stops working, new one works; weak new password → 400.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

#### [ ] PROF-005: User preferences

- **Description:** Settings that change API behaviour, e.g. default page size, default currency for salaries, time
  zone used by the dashboard's month buckets and "upcoming" windows.
- **Steps:**
  1. Decide which preferences actually affect behaviour; don't store settings nothing reads.
  2. Store as columns on the user (few, typed) rather than a JSON blob.
  3. Use them: e.g. the dashboard groups by month in the user's time zone (currently UTC).
- **Where:** `ApplicationUser`, `ProfileService`, `DashboardService`.
- **Depends on:** PROF-002.
- **Acceptance criteria:** changing a preference visibly changes a response (tested).
- **Priority:** Low · **Difficulty:** Medium · **Scope:** Optional
- **In this repo:** not started.

#### [ ] PROF-006: Delete account

- **Description:** Users can delete their account and all their data (privacy expectation).
- **Steps:** require `currentPassword`; `UserManager.DeleteAsync`; the `owner_id` foreign keys cascade, so companies,
  applications and children go too (verify in a test).
- **Where:** as PROF-001.
- **Depends on:** PROF-001.
- **Acceptance criteria:** after deletion, login fails and no rows with that `owner_id` remain.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

---

## C. Company management

```http
POST   /api/companies                    { "name": "Northwind Labs", "website": "https://northwind.example.com",
                                           "industry": "Software", "location": "Sydney" }  → 201 + Location
GET    /api/companies?search=north&industry=software&sort=Name&descending=false&page=1&pageSize=20 → 200 paged
GET    /api/companies/{id}               → 200 (with applicationCount) · 404
PUT    /api/companies/{id}               → 200 · 404 · 409 duplicate name
DELETE /api/companies/{id}               → 204 · 409 while it has applications
```

#### [x] COMP-001: Create a company

- **Steps:** `CreateCompanyRequest` + validator; `Company.Create(currentUserId, …)`; save; 201 with `Location`.
- **Where:** `Application/Companies/`, `API/Controllers/CompaniesController.cs`.
- **Depends on:** APP-007, DOM-004.
- **Acceptance criteria:** 201; the company belongs to the caller.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] COMP-002: Prevent duplicate companies

- **Description:** Names are unique per user, ignoring case and surrounding spaces; different users may use the same
  name.
- **Steps:** check `NormalizedName` before insert/update → `ConflictException`; the unique index catches races (map
  the unique-violation `DbUpdateException` to 409 too).
- **Depends on:** COMP-001, DB-004.
- **Acceptance criteria:** "canva " after "Canva" → 409; another user can create "Canva".
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] COMP-003: Get all companies (paged)

- **Steps:** query, `Select` to `CompanyDto` including `ApplicationCount` (a subquery count), `PagedResult`.
- **Depends on:** COMP-001, APP-006.
- **Acceptance criteria:** only the caller's companies; paging metadata correct.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] COMP-004: Search and filter companies

- **Steps:** `search` matches the name (case-insensitive contains, escaped); `industry` matches the industry.
- **Depends on:** COMP-003.
- **Acceptance criteria:** tests for case, partial match, `%` literal.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] COMP-005: Sort companies

- **Steps:** `sort=Name|ApplicationCount|Recent`, `descending`; id as the last sort key.
- **Depends on:** COMP-003.
- **Acceptance criteria:** each sort tested in both directions.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] COMP-006: Get a company by id

- **Depends on:** COMP-001.
- **Acceptance criteria:** 200; unknown or another user's id → 404.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] COMP-007: Update a company

- **Steps:** `UpdateCompanyRequest` (full replace); `company.Update(...)`; duplicate check excluding itself.
- **Depends on:** COMP-006, COMP-002.
- **Acceptance criteria:** 200; renaming to its own name in different case works.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] COMP-008: Delete a company

- **Steps:** refuse while it has applications (409, explaining why); otherwise delete, 204.
- **Depends on:** COMP-006.
- **Acceptance criteria:** 409 with applications; 204 without.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

---

## D. Job application management

```http
POST /api/applications   { "companyId": "…", "jobTitle": "Backend Engineer", "jobUrl": "https://…",
                           "location": "Sydney", "workMode": "Hybrid", "employmentType": "FullTime",
                           "salary": { "min": 140000, "max": 170000, "currency": "AUD" },
                           "appliedOn": "2026-12-10" }                       → 201 (status Applied)
GET  /api/applications?status=Applied&status=Interviewing&companyId=…&employmentType=FullTime
                      &appliedFrom=2026-11-01&appliedTo=2026-12-31&openOnly=true&search=engineer
                      &sort=AppliedOn&descending=true&page=1&pageSize=20   → 200 paged
GET  /api/applications/{id}     → 200 with interviews, statusHistory, allowedNextStatuses
PUT  /api/applications/{id}     → 200 · 409 when closed
DELETE /api/applications/{id}   → 204 (with interviews, notes and history)
```

#### [x] JOB-001: Create an application

- **Steps:** validator (company id required, title ≤ 200, URL absolute, salary, `appliedOn` not in the future); the
  company must exist **for this user** (else 400 on `companyId`); `JobApplication.Create`; 201.
- **Where:** `Application/JobApplications/`, `API/Controllers/JobApplicationsController.cs`.
- **Depends on:** APP-008, COMP-001.
- **Acceptance criteria:** with `appliedOn` → Applied, without → Wishlist; another user's company → 400.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-002: Track job title, salary, URL and submission date

- **Description:** Core fields of an application.
- **Steps:** covered by DOM-005/DOM-006 and JOB-001; `appliedOn` is set on create or when moving to Applied.
- **Depends on:** JOB-001.
- **Acceptance criteria:** fields round-trip; salary validated as a unit.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] JOB-003: Job description field

- **Description:** Store the job ad's description (ads disappear; you'll want it before an interview).
- **Steps:** `Description` (≤ 20 000, optional) on `JobApplication`, request DTOs, validators and the detail DTO (not
  in list items: too large); migration; optionally include it in `search`.
- **Where:** `Domain/Entities/JobApplication.cs`, `Application/JobApplications/`, migration.
- **Depends on:** JOB-001, DB-007.
- **Acceptance criteria:** saved and returned by `GET /{id}`; lists don't include it.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started (there is a free-text `notes` field).

#### [x] JOB-004: Get all applications (paged)

- **Steps:** project to a list DTO with company name; `PagedResult`; filter on entity columns before projecting (EF can't
  translate filters on a record constructor).
- **Depends on:** JOB-001, APP-006.
- **Acceptance criteria:** only the caller's applications.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-005: Get an application by id

- **Steps:** `Include` interviews and history; DTO with `allowedNextStatuses`.
- **Depends on:** JOB-001.
- **Acceptance criteria:** 200; other user's → 404.
- **Priority:** Critical · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-006: Update an application

- **Steps:** full replace of details, salary and notes; refuse when closed (409); `PUT /{id}/notes` updates only the
  notes field and works when closed.
- **Depends on:** JOB-005.
- **Acceptance criteria:** 409 for a closed application; notes-only update works.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-007: Search applications

- **Steps:** `search` matches job title or company name, case-insensitive, escaped; trigram indexes (DB-009).
- **Depends on:** JOB-004.
- **Acceptance criteria:** matches either field.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-008: Filter by status

- **Steps:** `status` repeatable (`?status=Applied&status=Interviewing`); `openOnly=true` excludes closed.
- **Depends on:** JOB-004.
- **Acceptance criteria:** multiple statuses combine with OR, other filters with AND.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-009: Filter by company

- **Depends on:** JOB-004.
- **Acceptance criteria:** `companyId` returns only that company's applications.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-010: Filter by employment type and work mode

- **Depends on:** JOB-004.
- **Acceptance criteria:** exact matches, tested.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] JOB-011: Filter by location

- **Description:** Your brief asks for it; not implemented yet.
- **Steps:** `location` parameter, case-insensitive contains (same `SearchPattern` approach); add a trigram index on
  `upper(location)` only if `EXPLAIN` shows it's needed; add to the validator (≤ 200), Swagger docs, README table and
  a test.
- **Where:** `Application/JobApplications/JobApplicationDtos.cs` (query), `JobApplicationService.cs`.
- **Depends on:** JOB-004.
- **Acceptance criteria:** `?location=sydney` matches "Sydney, NSW"; combined with other filters by AND.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

#### [x] JOB-012: Filter by date

- **Steps:** `appliedFrom`, `appliedTo` (inclusive, `yyyy-MM-dd`); validator: from ≤ to.
- **Depends on:** JOB-004.
- **Acceptance criteria:** range edges inclusive; unapplied applications excluded.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-013: Sort and paginate applications

- **Steps:** `sort=Recent|AppliedOn|Company|JobTitle|CreatedAt`, `descending`, id tie-break.
- **Depends on:** JOB-004.
- **Acceptance criteria:** no duplicates or gaps across pages (tested).
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] JOB-014: Delete an application

- **Steps:** delete the aggregate; children cascade.
- **Depends on:** JOB-005.
- **Acceptance criteria:** 204; its interviews and notes are gone.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

---

## E. Application status management

```http
POST /api/applications/{id}/status   { "status": "Interviewing", "note": "Recruiter call booked" }
→ 200 · 409 "Cannot change status from Wishlist to Offer. Allowed: Applied, Withdrawn."
GET  /api/applications/{id}/status-history   → 200 [ { "fromStatus", "toStatus", "note", "changedAtUtc" } ]
```

#### [x] STAT-001: Change status endpoint

- **Steps:** `ChangeStatusRequest(status, note, appliedOn)` + validator; service loads, calls `ChangeStatus`/
  `MarkAsApplied`, saves; returns the application.
- **Depends on:** DOM-007, JOB-005.
- **Acceptance criteria:** allowed transitions → 200; others → 409 listing the allowed ones.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] STAT-002: Status history with timestamps

- **Steps:** `GET /{id}/status-history`, oldest first; included in the detail DTO.
- **Depends on:** DOM-008.
- **Acceptance criteria:** one entry per successful change, with note and UTC time.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] STAT-003: Side effects of status changes

- **Steps:** closing sets `closedAtUtc` and cancels pending interviews; the first interview moves Applied →
  Interviewing.
- **Depends on:** STAT-001, DOM-009.
- **Acceptance criteria:** tested in domain and integration tests.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] STAT-004: Allowed next statuses in responses

- **Description:** Clients shouldn't hard-code the workflow.
- **Depends on:** STAT-001.
- **Acceptance criteria:** `allowedNextStatuses` matches the transition table; empty when closed.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

---

## F. Interview management

```http
POST /api/applications/{id}/interviews     { "type": "Technical", "scheduledAtUtc": "2026-12-18T01:00:00Z",
                                             "location": "https://meet.example.com/abc", "notes": "…" } → 201
GET  /api/applications/{id}/interviews     → 200 (earliest first)
GET  /api/applications/{id}/interviews/{interviewId}
PUT  /api/applications/{id}/interviews/{interviewId}           → 200 (pending only)
POST /api/applications/{id}/interviews/{interviewId}/outcome   { "outcome": "Passed", "notes": "…" } → 200
DELETE /api/applications/{id}/interviews/{interviewId}         → 204
GET  /api/interviews?from=…&to=…&outcome=Pending&type=Technical&page=1     → 200 paged, all applications
GET  /api/interviews/upcoming?days=14                                      → 200 paged
```

#### [x] INT-001: Schedule an interview

- **Steps:** validator (type, UTC time, lengths); `ScheduleInterview` enforces status, applied date and clash rules.
- **Where:** `Application/Interviews/`, `API/Controllers/InterviewsController.cs`.
- **Depends on:** DOM-009, JOB-005.
- **Acceptance criteria:** 201; Wishlist/closed → 409; before applied date → 422; same minute → 409.
- **Priority:** Critical · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] INT-002: List and get interviews of an application

- **Depends on:** INT-001.
- **Acceptance criteria:** earliest first; another user's → 404.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] INT-003: Update or reschedule an interview

- **Depends on:** INT-001.
- **Acceptance criteria:** pending interviews on open applications only; others → 409.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] INT-004: Record the result (and cancel)

- **Description:** Outcome Passed, Failed or Cancelled, recorded once. Cancelling is recording `Cancelled`, which
  keeps the history (unlike deleting).
- **Depends on:** INT-001.
- **Acceptance criteria:** second outcome → 409; omitted `notes` keep the existing notes.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] INT-005: Delete an interview

- **Description:** For one entered by mistake; open applications only.
- **Depends on:** INT-001.
- **Acceptance criteria:** 204; on a closed application → 409.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [ ] INT-006: Separate meeting link and feedback fields

- **Description:** Today `location` holds either a place or a link, and `notes` holds prep notes and feedback alike.
  Separate fields make the data clearer.
- **Steps:** add `MeetingUrl` (absolute http/https, optional) and `Feedback` (≤ 4000, set with the outcome) to
  `Interview`; update DTOs, validators, the outcome request, migration, docs, Postman.
- **Where:** `Domain/Entities/Interview.cs`, `Application/Interviews/`, migration.
- **Depends on:** INT-004.
- **Acceptance criteria:** both fields round-trip; invalid URL → 400.
- **Priority:** Low · **Difficulty:** Easy · **Scope:** Optional
- **In this repo:** not started (`location` and `notes` cover these).

#### [x] INT-007: Upcoming interviews and cross-application queries

- **Steps:** `GET /api/interviews` (filters: from/to, outcome, type, application, company; paged) and
  `/upcoming?days=` (pending, from now, soonest first; partial index).
- **Where:** `Application/Interviews/InterviewQueries.cs`, `API/Controllers/InterviewScheduleController.cs`.
- **Depends on:** INT-001, DB-009.
- **Acceptance criteria:** window edges tested with a fake clock.
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

---

## G. Notes management

```http
POST   /api/applications/{id}/notes            { "content": "Recruiter said feedback by Friday." } → 201
GET    /api/applications/{id}/notes            → 200 (newest first)
GET    /api/applications/{id}/notes/{noteId}   → 200
PUT    /api/applications/{id}/notes/{noteId}   { "content": "…" } → 200 (updatedAtUtc set)
DELETE /api/applications/{id}/notes/{noteId}   → 204
```

#### [x] NOTE-001: Create a note

- **Where:** `Application/Notes/`, `API/Controllers/ApplicationNotesController.cs`.
- **Depends on:** DOM-010, JOB-005.
- **Acceptance criteria:** 201; blank → 400; works on closed applications.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] NOTE-002: List and get notes

- **Depends on:** NOTE-001.
- **Acceptance criteria:** newest first; another user's → 404.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] NOTE-003: Update a note

- **Depends on:** NOTE-001.
- **Acceptance criteria:** `updatedAtUtc` set; content validated.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] NOTE-004: Delete a note

- **Depends on:** NOTE-001.
- **Acceptance criteria:** 204; then 404.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

---

## H. Dashboard and statistics

```http
GET /api/dashboard?months=6&nextInterviews=5
→ 200 { "totals": {…}, "byStatus": [...], "conversion": { "responseRate", "interviewRate", "offerRate", … },
        "interviews": { "passed", "failed", "pending", "overdue", "upcomingNext7Days", … },
        "appliedByMonth": [...], "nextInterviews": [...] }
```

#### [x] DASH-001: Totals and applications by status

- **Steps:** aggregate queries in the database (`GroupBy` + `Count`), every status listed including zeros.
- **Where:** `Application/Dashboard/DashboardService.cs`, `API/Controllers/DashboardController.cs`.
- **Depends on:** APP-011.
- **Acceptance criteria:** figures match a known data set (tests).
- **Priority:** High · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [x] DASH-002: Upcoming interviews on the dashboard

- **Depends on:** INT-007.
- **Acceptance criteria:** the next N pending interviews within 30 days, with job title and company.
- **Priority:** High · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** done.

#### [x] DASH-003: Monthly application statistics

- **Steps:** applications per applied month for the last `months` (1–24), oldest first, including empty months.
- **Depends on:** DASH-001.
- **Acceptance criteria:** month edges tested.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done (months in UTC; see PROF-005 for the user's time zone).

#### [x] DASH-004: Offer rate and conversion funnel

- **Steps:** of applications ever applied for: responded, reached interview, reached offer, accepted; rates 0–1 rounded
  to 4 places; null when nothing applied for.
- **Depends on:** DASH-001.
- **Acceptance criteria:** exact rates tested.
- **Priority:** Medium · **Difficulty:** Medium · **Scope:** MVP
- **In this repo:** done.

#### [ ] DASH-005: Interview success rate

- **Description:** The dashboard returns counts by outcome but not the rate itself.
- **Steps:** add `interviews.successRate = passed / (passed + failed)`, null when both are zero (cancelled and pending
  excluded); document it; test it.
- **Where:** `Application/Dashboard/`.
- **Depends on:** DASH-001.
- **Acceptance criteria:** 3 passed, 1 failed, 2 cancelled → 0.75.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** partly: `passed` and `failed` counts exist.

#### [ ] DASH-006: Applications by company

- **Steps:** top N companies by application count (`GroupBy(CompanyId)`, join name), with open/closed split; a
  `topCompanies` parameter (0–20).
- **Where:** `Application/Dashboard/`.
- **Depends on:** DASH-001.
- **Acceptance criteria:** ordered by count, then name; only the caller's data.
- **Priority:** Medium · **Difficulty:** Easy · **Scope:** MVP
- **In this repo:** not started.

#### [ ] DASH-007: Activity trends

- **Description:** Beyond applications per month: weekly activity (applications sent, interviews held, status
  changes) to show momentum.
- **Steps:** `GET /api/dashboard/activity?weeks=12` grouping `status_changes.changed_at_utc` and
  `interviews.scheduled_at_utc` by ISO week (`date_trunc('week', …)`), including empty weeks.
- **Where:** `Application/Dashboard/`, `DashboardController`.
- **Depends on:** DASH-003.
- **Acceptance criteria:** week buckets tested with a fake clock.
- **Priority:** Low · **Difficulty:** Medium · **Scope:** Optional
- **In this repo:** partly: monthly applied counts only.
