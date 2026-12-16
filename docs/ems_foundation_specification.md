# EMS Foundation and Employee Time Tracking: Feature Specification

Status: Implemented (microservice-ready)
Branch context: `ui-design-system`
Related docs: `User_Roles_And_Rights.md`, `Architecture_Module_Boundaries.md`, `ui_ux_specification.md`, `loan_lifecycle_file_revamp_specification.md`

---

## 1. Purpose and scope

### 1.1 Purpose
Lay the first foundation of a future Employee Management System (EMS), designed from day one so the **EMS module can be extracted into a standalone microservice** with minimal rewiring:

1. An **Employee** master table in a dedicated `ems` Postgres schema with per-tenant auto-generated numeric employee codes.
2. A **user-to-employee mapping** table owned by EMS, so a login (`auth.users`) can be tied to an employee record without coupling Identity to EMS.
3. **User screens** that enrich visible users with *Employee* or *Other* status via EMS, with employee search/select, inline create-new, and explicit link/unlink.
4. **Time tracking**: a user who is an employee can record **time-in** and **time-out**. Full history is kept, and forgotten entries auto-close at the tenant's day end using a self-contained EMS worker.

### 1.2 In scope
- Two separate migrations:
  - `012_tenant_timezone.sql` (System module): `system.tenant_settings.time_zone`.
  - `013_ems.sql` (EMS module): `ems` schema, four tables (`employee_code_sequences`, `employees`, `user_employee_map`, `time_entries`), and conditional `app_user` grants.
- New EMS backend module (`Domain`, `Contracts`, `Application`, `Infrastructure`) under a single API prefix `/api/v1/ems/*`, with `ConnectionStrings:EmsConnection` fallback to `DefaultConnection`.
- `ITenantTimeZoneProvider` in `BuildingBlocks.Contracts` / `System.Infrastructure` (cached).
- One additive contract method on `IIdentityModuleApi`: batched `GetUsersByIdsAsync` (zero dependency from Identity onto EMS; Identity's auth hot path and user queries remain completely EMS-free).
- UI: Users page enrichment & link/unlink, Employees page (`/admin/employees`), My time tracking page (`/time-tracking`), Admin time entries page (`/admin/time-entries`).
- New rights: `employees.manage`, `timetracking.record`, `timetracking.view_all`.

### 1.3 Out of scope (future)
- Restricting time tracking to the office location (IP allow-list or geofence). Only the hook and IP capture are built here (section 8).
- Leave, payroll, shifts, attendance policies, approvals, manual correction workflow.
- Org structure (departments and designations as master tables). These stay free-text columns in v1.
- Exposing time-entry `notes` in the UI (column is kept in schema for future use).
- Link/unlink history audit table beyond `created_by` / `created_at` on `user_employee_map`.
- Importing employees and CSV export for time entries.

---

## 2. Decisions

| # | Decision |
|---|----------|
| D1 | A new **EMS module** (`Domain` / `Contracts` / `Application` / `Infrastructure`), like Loans and Leads. **Strict one-way dependency:** `EMS → Identity.Contracts` and `EMS → BuildingBlocks.Contracts` (`ITenantTimeZoneProvider`). **No module depends on EMS.** |
| D2 | A new Postgres schema **`ems`** in its own migration (`013_ems.sql`). No foreign keys across schemas; cross-module references are plain ids. Within `ems`, composite FKs on `(tenant_id, employee_id)` enforce tenant integrity at the DB layer. |
| D3 | **Many users to one employee.** `user_employee_map.user_id` is unique; `employee_id` is not. A user maps to at most one employee. |
| D4 | An employee can exist **without** a user (staff who never log in). A user can exist **without** an employee ("Other"). Employee profile fields (`full_name`, `email`, `phone_number`) are independent of `auth.users` after creation. |
| D5 | Time tracking allows **multiple sessions per day**. Each time-in creates a row; time-out closes it. Only **one open entry per employee** at a time. |
| D6 | All timestamps are stamped **server-side in UTC** (`TIMESTAMPTZ`). The client never sends the time. |
| D7 | Time entries are **never deleted** in the normal flow. They are the history. |
| D8 | `employee_code` is **always auto-generated per tenant as plain digits starting at `1`** (`1`, `2`, `3`, …) via `ems.employee_code_sequences` (same pattern as `loans.application_number_sequences`). It is read-only and never entered manually. |
| D9 | **Strict link / unlink.** Linking an already-linked user is rejected with `USER_ALREADY_LINKED`. To move a user to a different employee, the admin explicitly unlinks first, then links. |
| D10 | **Auto-closed entries (`AUTO_DAY_END`) are excluded from worked-hours totals** and flagged as *Auto-closed (needs review)* so forgotten time-outs never inflate hours. |
| D11 | **Per-tenant timezone** lives on `system.tenant_settings.time_zone` (IANA ID, default `'Asia/Kolkata'`), added in its own System migration (`012_tenant_timezone.sql`). At clock-in, EMS stamps `local_date` and `auto_close_at` (next-day `00:00` local in UTC) directly onto `ems.time_entries`, making the auto-close worker 100% self-contained inside EMS. |
| D12 | **Single API Gateway prefix `/api/v1/ems/*`.** Every EMS endpoint (employees, user-links, `me`, time-tracking) sits under `/api/v1/ems/*` so gateway extraction is a single prefix rule. Identity's login/refresh hot path never calls EMS. |

---

## 3. Data model

Follow `rclimit-db/README.md`: no `BEGIN`/`COMMIT` in migration files, `UUID PRIMARY KEY DEFAULT gen_random_uuid()`, `TIMESTAMPTZ NOT NULL DEFAULT now()`, `ix_/uq_/ck_` names, `CHECK` constraints for enums.

### 3.1 `system.tenant_settings` (`012_tenant_timezone.sql` — System module)
Kept separate from EMS migrations so EMS's schema scripts never touch `system.*`.

| Column | Type | Notes |
|--------|------|-------|
| `time_zone` | VARCHAR(64) NOT NULL DEFAULT `'Asia/Kolkata'` | IANA timezone identifier (e.g., `Asia/Kolkata`, `UTC`) |

### 3.2 `ems.employee_code_sequences` (`013_ems.sql`)
Mirrors `loans.application_number_sequences`.

| Column | Type | Notes |
|--------|------|-------|
| `tenant_id` | UUID PK | One row per tenant |
| `next_value` | BIGINT NOT NULL DEFAULT 1 | Next digit-only employee code to issue (`1`, `2`, `3`, …) |

Atomic allocation in SQL (works even if a tenant has no pre-seeded row yet):
```sql
INSERT INTO ems.employee_code_sequences (tenant_id, next_value)
VALUES (@tenantId, 2)
ON CONFLICT (tenant_id)
DO UPDATE SET next_value = ems.employee_code_sequences.next_value + 1
RETURNING next_value - 1;
```

### 3.3 `ems.employees` (`013_ems.sql`)

| Column | Type | Notes |
|--------|------|-------|
| `employee_id` | UUID PK | |
| `tenant_id` | UUID NOT NULL | Plain column, filtered in queries |
| `employee_code` | VARCHAR(30) NOT NULL | Auto-generated plain digits (`'1'`, `'2'`, …), unique per tenant, read-only |
| `full_name` | VARCHAR(200) NOT NULL | |
| `email` | VARCHAR(320) NULL | |
| `phone_number` | VARCHAR(20) NULL | Validated with `IndianMobileNumber.ValidateOptional` |
| `designation` | VARCHAR(100) NULL | Free text for v1 |
| `department` | VARCHAR(100) NULL | Free text for v1 |
| `date_of_joining` | DATE NULL | |
| `is_active` | BOOLEAN NOT NULL DEFAULT true | |
| `created_at` | TIMESTAMPTZ NOT NULL DEFAULT now() | |
| `created_by` | UUID NULL | User id |
| `updated_at` | TIMESTAMPTZ NULL | |

Constraints and indexes:
- `uq_employees_tenant_code` UNIQUE `(tenant_id, employee_code)`
- `uq_employees_tenant_id` UNIQUE `(tenant_id, employee_id)` (target for tenant-safe composite FKs)
- `ix_employees_tenant_name` on `(tenant_id, full_name)` for search

### 3.4 `ems.user_employee_map` (`013_ems.sql`)

| Column | Type | Notes |
|--------|------|-------|
| `map_id` | UUID PK | |
| `tenant_id` | UUID NOT NULL | |
| `user_id` | UUID NOT NULL | Plain id of `auth.users.user_id`, no FK |
| `employee_id` | UUID NOT NULL | Composite FK `(tenant_id, employee_id)` to `ems.employees` |
| `created_at` | TIMESTAMPTZ NOT NULL DEFAULT now() | |
| `created_by` | UUID NULL | |

Constraints and indexes:
- `uq_user_employee_map_user` UNIQUE `(user_id)`: at most one employee per user
- `ix_user_employee_map_employee` on `(employee_id)`: many users per employee allowed
- `ix_user_employee_map_tenant_user` on `(tenant_id, user_id)` for fast batch user-link lookups
- FK `(tenant_id, employee_id)` to `ems.employees(tenant_id, employee_id)`

Unlinking a user deletes the mapping row. The employee and any time entries stay.

### 3.5 `ems.time_entries` (`013_ems.sql`)

| Column | Type | Notes |
|--------|------|-------|
| `time_entry_id` | UUID PK | |
| `tenant_id` | UUID NOT NULL | |
| `employee_id` | UUID NOT NULL | Composite FK `(tenant_id, employee_id)` to `ems.employees` |
| `recorded_by_user_id` | UUID NOT NULL | The user who clocked in (several users may map to one employee) |
| `closed_by_user_id` | UUID NULL | The user who manually clocked out; NULL while open or when `close_reason = 'AUTO_DAY_END'` |
| `local_date` | DATE NOT NULL | Calendar date of `time_in_at` in the tenant's timezone (stamped at clock-in) |
| `auto_close_at` | TIMESTAMPTZ NOT NULL | Tenant next-day `00:00:00` in UTC (stamped at clock-in; generalizes to shift end later) |
| `time_in_at` | TIMESTAMPTZ NOT NULL | Server UTC time |
| `time_out_at` | TIMESTAMPTZ NULL | NULL means the entry is open |
| `time_in_ip` | VARCHAR(64) NULL | Caller IP (via `RequestHostResolver.ClientIp`), stored for future location check |
| `time_out_ip` | VARCHAR(64) NULL | Caller IP on manual clock-out; NULL for auto-close |
| `close_reason` | VARCHAR(20) NULL | `MANUAL` or `AUTO_DAY_END`; NULL while open. Future values such as `AUTO_SHIFT_END` or `ADMIN_CORRECTION` |
| `notes` | VARCHAR(500) NULL | Reserved for future use (not exposed in v1 UI) |
| `created_at` | TIMESTAMPTZ NOT NULL DEFAULT now() | |

Constraints and indexes:
- `ck_time_entries_auto_close_after_in`: `auto_close_at > time_in_at`
- `ck_time_entries_out_after_in`: `time_out_at IS NULL OR time_out_at > time_in_at`
- `ck_time_entries_close_reason`: `(close_reason IS NULL OR close_reason IN ('MANUAL','AUTO_DAY_END')) AND ((time_out_at IS NULL) = (close_reason IS NULL))`
- `ck_time_entries_closed_by`: `close_reason IS DISTINCT FROM 'AUTO_DAY_END' OR closed_by_user_id IS NULL`
- `uq_time_entries_open`: partial UNIQUE on `(employee_id) WHERE time_out_at IS NULL`. Database guarantee of one open entry per employee, even under concurrent requests.
- `ix_time_entries_open_auto_close`: partial index on `(auto_close_at) WHERE time_out_at IS NULL` for instant auto-close worker scans.
- `ix_time_entries_employee_date` on `(tenant_id, employee_id, local_date DESC, time_in_at DESC)` for employee history queries.
- `ix_time_entries_tenant_date` on `(tenant_id, local_date DESC, time_in_at DESC)` for admin time-entries queries.
- FK `(tenant_id, employee_id)` to `ems.employees(tenant_id, employee_id)`

The tracking is per **employee**, not per user. If two users map to the same employee, they share one clock; `recorded_by_user_id` and `closed_by_user_id` record who performed each action.

### 3.6 Repo changes that go with the migrations
- `rclimit-db/migrations/012_tenant_timezone.sql`:
  - `ALTER TABLE system.tenant_settings ADD COLUMN IF NOT EXISTS time_zone VARCHAR(64) NOT NULL DEFAULT 'Asia/Kolkata';`
- `rclimit-db/migrations/013_ems.sql`:
  - `CREATE SCHEMA IF NOT EXISTS ems;` and the four tables above.
  - Conditional `app_user` grants on schema `ems` (matching `010_app_role_grants.sql`; never edit an applied migration).
- `rclimit-db/scripts/drop_all.sql`: add `DROP SCHEMA IF EXISTS ems CASCADE;`.
- `rclimit-db/README.md`: add `012_tenant_timezone.sql`, `013_ems.sql`, and `ems` to the documentation.
- `rclimit-db/seed/001_tenant_and_access.sql`: idempotent inserts for the three rights in section 4 (`ON CONFLICT (code) DO NOTHING`; the existing system-role `CROSS JOIN` automatically grants them to `SuperAdmin`).

---

## 4. Rights

| Right | Module | Purpose |
|-------|--------|---------|
| `employees.manage` | `ems` | View, create and edit employees; view user-employee links; link and unlink users |
| `timetracking.record` | `ems` | Check own employee status (`/ems/me`); clock in and out; view own status and history |
| `timetracking.view_all` | `ems` | View all employees' time entries |

Seeded globally in `auth.rights` and automatically granted to `SuperAdmin` (system role). Update `docs/User_Roles_And_Rights.md` when implemented.

JWT validation and `[HasRight(...)]` are completely stateless (reading `role` and `right` claims from the JWT without touching `auth.*`), so authorization works unchanged when EMS runs as a standalone service.

Clock-in and clock-out also require that the caller **is mapped to an active employee**; holding `timetracking.record` alone is not enough.

---

## 5. Backend design

### 5.1 Module layout and strict one-way boundaries
`rclimit-backend-api/src/Modules/Ems/RCLimit.Modules.Ems.{Domain,Contracts,Application,Infrastructure}`, added to `RCLimit.slnx` and registered through `AddEmsModule` (and `.AddApplicationPart(typeof(EmsModuleRegistration).Assembly)`) in `Program.cs` next to Loans and Leads.

**Strict DAG (no cycles, no reverse dependencies onto EMS):**
- `Ems.Application` → `RCLimit.Modules.Identity.Contracts` (`IIdentityModuleApi`: `ValidateUserExistsAsync` on link, and batched `GetUsersByIdsAsync` for employee detail & admin time-entry actor names).
- `Ems.Application` → `RCLimit.BuildingBlocks.Contracts` (`ITenantTimeZoneProvider`: `GetTimeZoneIdAsync(Guid tenantId)`, implemented and memory-cached in `RCLimit.Modules.System.Infrastructure`, mirroring `ITenantSessionPolicyProvider`).
- **Zero modules depend on `Ems`:** `Identity`, `System`, `Loans`, `Leads`, `Accounting`, and `Partners` have **no reference** to `RCLimit.Modules.Ems.*`.
- `ModuleBoundaryTests` passes without changes.

**Database connection configuration:**
- `AddEmsModule` configures `EmsDbContext` with:
  ```csharp
  configuration.GetConnectionString("EmsConnection")
      ?? configuration.GetConnectionString("DefaultConnection")
  ```
  Moving EMS to a dedicated Postgres database later requires only adding `ConnectionStrings:EmsConnection`.

Layer contents:
- **Domain**: `Employee`, `UserEmployeeMap`, `TimeEntry` (private setters, factory methods). `TimeEntry.ClockIn(...)`, `TimeEntry.ClockOutManual(...)`, and `TimeEntry.AutoCloseAtDayEnd(...)` hold all invariants. Pure `TenantDayBoundary` helper computing `(localDate, autoCloseAtUtc)` for any `(utcNow, timeZoneId)`.
- **Contracts**: `EmployeeSummaryDto` (`EmployeeId`, `EmployeeCode`, `FullName`, `IsActive`), `EmployeeDto`, `TimeEntryDto`, and `IEmsModuleApi` (kept slim for any future in-process consumers; unused by Identity).
- **Application**: one MediatR command or query per file, scoped by `tenant.TenantId`, using `ValidationException`, `NotFoundException`, `BusinessRuleException`. Shared `ITimeEntryAutoCloseService` used by `TimeEntryAutoCloseWorker` and lazy per-employee checks. `ITimeEntryPolicy` hook (section 8).
- **Infrastructure**: `EmsDbContext` (`HasDefaultSchema("ems")`), `Persistence/Configurations/*` with explicit snake_case column names, `TimeEntryAutoCloseWorker` (`BackgroundService`), controllers (`EmployeesController`, `UserLinksController`, `TimeTrackingController`), `EmsModuleRegistration`.

### 5.2 Application operations

| Operation | Notes |
|-----------|-------|
| `GetMyEmsProfileQuery` | Lightweight query for `GET /api/v1/ems/me`: returns `{ isEmployee, employee }` (`200 OK` whether linked or not) so the UI knows whether to show the *Time tracking* nav item without touching Identity's auth hot path |
| `CreateEmployeeCommand` | Atomically allocates next digit-only `employee_code` from `ems.employee_code_sequences` for `tenant.TenantId`; validates optional phone (`IndianMobileNumber.ValidateOptional`) and email format |
| `UpdateEmployeeCommand` | Updates profile fields and `isActive`; `employee_code` is immutable |
| `GetEmployeesQuery` | Paged, sortable, `search` (matches code, name, email, designation, department), `isActive` filter (`SortMap` + `PageQuery` pattern). Includes `linkedUsersCount` |
| `GetEmployeeByIdQuery` | Returns employee details plus read-only `linkedUsers: [{ userId, fullName, email }]` resolved in one batched call to `IIdentityModuleApi.GetUsersByIdsAsync` (gracefully falls back to `userId` if a user is missing) |
| `SearchEmployeesQuery` | Light lookup for combobox: `employeeId`, `employeeCode`, `fullName`, `designation`. Active employees only, min 2 characters, top 10 |
| `GetUserLinksBatchQuery` | Given `userIds` (capped at e.g. 200 per request), returns linked `EmployeeSummaryDto` per `userId` in the current tenant. Used by `UsersPage` to enrich visible rows without coupling Identity to EMS |
| `LinkUserToEmployeeCommand` | Strict (D9): rejects with `USER_ALREADY_LINKED` if the user is already linked to any employee; rejects if the employee is missing/inactive (`EMPLOYEE_INACTIVE`), or if the user does not belong to the tenant (`IIdentityModuleApi.ValidateUserExistsAsync`) |
| `UnlinkUserFromEmployeeCommand` | Removes mapping row; first runs lazy per-employee auto-close (`auto_close_at <= now()`); blocked with `OPEN_TIME_ENTRY_EXISTS` while the linked employee still has an open entry recorded by that user |
| `ClockInCommand` | Resolves employee from caller; fails if not an employee (`NOT_AN_EMPLOYEE`) or inactive (`EMPLOYEE_INACTIVE`); runs lazy per-employee auto-close; evaluates `ITimeEntryPolicy`; resolves tenant timezone via `ITenantTimeZoneProvider` to stamp `local_date` and `auto_close_at`; fails with `ALREADY_CLOCKED_IN` if open entry exists (also maps Npgsql `23505` on `uq_time_entries_open` to `ALREADY_CLOCKED_IN`); stamps UTC `now()`, `time_in_ip`, `recorded_by_user_id` |
| `ClockOutCommand` | Resolves employee from caller; fails if not an employee; runs lazy per-employee auto-close; fails with `NOT_CLOCKED_IN` if no open entry; evaluates `ITimeEntryPolicy`; stamps UTC `now()`, `time_out_ip`, `closed_by_user_id`, `close_reason = 'MANUAL'` |
| `GetMyTimeStatusQuery` | Resolves employee from caller (`NOT_AN_EMPLOYEE` if unlinked); runs lazy per-employee auto-close; resolves today's `local_date` in tenant timezone; returns employee summary, `timeZone`, `isClockedIn`, current open entry (if any), `todayWorkedMinutes` (closed `MANUAL` entries with `local_date = today` + running open entry elapsed time; `AUTO_DAY_END` excluded), and `todayAutoClosedCount` |
| `GetMyTimeEntriesQuery` | Paged history for caller's employee, filter by `fromDate` / `toDate` directly against indexed `local_date` |
| `GetTimeEntriesQuery` | Paged history for all employees in tenant; filter by `employeeId`, `fromDate` / `toDate` (against `local_date`), `status` (`open` \| `closed` \| `auto_closed`). Batch-resolves actor names (`recordedByName`, `closedByName`) via `IIdentityModuleApi.GetUsersByIdsAsync` |

### 5.3 API (single `/api/v1/ems/*` prefix)

Responses use the existing `HateoasResponse<object>` envelope with `PageMeta` and links. Literal routes are declared before `{id:guid}` routes.

| Method and route | Right | Purpose |
|------------------|-------|---------|
| `GET /api/v1/ems/me` | `timetracking.record` | Lightweight `{ isEmployee, employee }` check for nav visibility (`200 OK` even when not linked) |
| `GET /api/v1/ems/employees` | `employees.manage` | Paged list with `linkedUsersCount` |
| `GET /api/v1/ems/employees/lookup?q=` | `employees.manage` | Combobox search (active employees, min 2 chars) |
| `GET /api/v1/ems/employees/{id:guid}` | `employees.manage` | Employee detail + read-only linked users list |
| `POST /api/v1/ems/employees` | `employees.manage` | Create (auto-generates digit-only `employeeCode`) |
| `PUT /api/v1/ems/employees/{id:guid}` | `employees.manage` | Update profile / activate / deactivate |
| `POST /api/v1/ems/user-links/lookup` | `employees.manage` | Body `{ "userIds": [...] }` → batch map of linked employees for `UsersPage` visible rows |
| `PUT /api/v1/ems/user-links/{userId:guid}` | `employees.manage` | Body `{ "employeeId": "<guid>" }` to link (strict — rejects if already linked), `{ "employeeId": null }` to unlink |
| `GET /api/v1/ems/time-tracking/me` | `timetracking.record` | Current status + today's totals (lazily auto-closes expired entries) |
| `POST /api/v1/ems/time-tracking/me/clock-in` | `timetracking.record` | Time-in (empty body) |
| `POST /api/v1/ems/time-tracking/me/clock-out` | `timetracking.record` | Time-out (empty body) |
| `GET /api/v1/ems/time-tracking/me/entries` | `timetracking.record` | Own paged history (`fromDate`, `toDate`, paging) |
| `GET /api/v1/ems/time-tracking/entries` | `timetracking.view_all` | All employees' paged history (`employeeId`, `fromDate`, `toDate`, `status`, paging) |

Clock-in and clock-out accept no client timestamp. The server stamps `DateTime.UtcNow` and extracts the caller IP using the existing `RequestHostResolver.ClientIp(HttpContext, authOptions.Value)` (which already enforces trusted-edge `X-Forwarded-For` handling).

### 5.4 Minimal Identity & System additions
- **Identity (`IIdentityModuleApi`)**: add a single batched read method (also addressing Gap 1 of `Architecture_Module_Boundaries.md`):
  - `Task<IReadOnlyDictionary<Guid, UserSummaryDto>> GetUsersByIdsAsync(IEnumerable<Guid> userIds, CancellationToken ct = default)` (scoped to current tenant via `ITenantContext`; returns `UserId`, `FullName`, `Email`).
  - **Zero changes** to `UserDto`, `SessionService`, `AuthController`, `GetUsersQuery`, or `UsersController`. Identity never imports or calls EMS.
- **System (`ITenantTimeZoneProvider`)**:
  - Interface in `RCLimit.BuildingBlocks.Contracts`: `Task<string> GetTimeZoneIdAsync(Guid tenantId, CancellationToken ct = default)`.
  - Implementation in `RCLimit.Modules.System.Infrastructure` reads `system.tenant_settings.time_zone` (fallback `'Asia/Kolkata'`) with short-lived `IMemoryCache` caching (e.g., 5 minutes), mirroring `TenantSessionPolicyProvider`.

### 5.5 Errors

| Case | Error |
|------|-------|
| Clock in while already clocked in | `BusinessRuleException`, code `ALREADY_CLOCKED_IN` |
| Concurrent double clock-in (`uq_time_entries_open` violation) | Map Npgsql `23505` on `uq_time_entries_open` to `BusinessRuleException`, code `ALREADY_CLOCKED_IN` |
| Clock out with no open entry | `BusinessRuleException`, code `NOT_CLOCKED_IN` |
| Caller is not mapped to an employee | `BusinessRuleException`, code `NOT_AN_EMPLOYEE` |
| Employee inactive (on link or clock-in) | `BusinessRuleException`, code `EMPLOYEE_INACTIVE` |
| Link a user who is already linked (D9) | `BusinessRuleException`, code `USER_ALREADY_LINKED` |
| Unlink a user who has an open entry for that employee | `BusinessRuleException`, code `OPEN_TIME_ENTRY_EXISTS` |
| Future location policy denial (section 8) | `BusinessRuleException`, code `OUTSIDE_ALLOWED_LOCATION` |

---

## 6. Frontend design

Follow `ui_ux_specification.md`: semantic tokens only (`npm run lint` checks), `lib/format.ts` for dates and durations, `StatusBadge` / `Badge` for statuses, loading/empty/error states, usable at 320 px, filters in the URL via `useListState`.

### 6.1 Navigation & routing (`layouts/navigation.ts`, `layouts/Sidebar.tsx`, `layouts/CommandPalette.tsx`, `App.tsx`)
- **Employee detection without coupling auth (`useEmsEmployee` / `AppShell`):**
  - When authenticated and `hasRight('timetracking.record')`, the shell performs one lightweight `GET /api/v1/ems/me` call on mount (cached for the session; if EMS fails/is unreachable, silently defaults to `isEmployee = false` so the rest of the app is unaffected).
- **Workspace** (`WORKSPACE` in `navigation.ts`):
  - Add **Time tracking** (`/time-tracking`, `Clock` icon), visible **only** when `isEmployee && hasRight('timetracking.record')`. Update `Sidebar.tsx` and `CommandPalette.tsx` to filter `WORKSPACE` items by optional `right` and `requiresEmployee` flags.
- **Administration → Access control** (`GROUPS` `id: 'access'` + `SettingsLayout section="access"`):
  - **Users** (`/admin/users`, right `users.manage`) — existing
  - **Employees** (`/admin/employees`, right `employees.manage`) — new
  - **Time entries** (`/admin/time-entries`, right `timetracking.view_all`) — new
  - **Roles** (`/admin/roles`, right `roles.manage`) — existing
  - **Rights** (`/admin/rights`, right `rights.manage`) — existing

### 6.2 Users page (`pages/admin/UsersPage.tsx`)
- **List enrichment (strictly client-composed, zero Identity → EMS coupling):**
  - `UsersPage` continues to fetch `GET /api/v1/users` from Identity.
  - When the caller has `employees.manage`, after each page loads, `UsersPage` makes one batched `POST /api/v1/ems/user-links/lookup` call for the visible page's `userIds` and renders the *Type* column (`Badge`: *Employee* with `fullName` + `#employeeCode` secondary text, or *Other*; mobile `badge` slot). If EMS is temporarily unavailable, the Users list still renders cleanly without blocking.
  - No server-side `userType` filter on `GET /api/v1/users` (browsing/filtering employees lives on `/admin/employees`).
- **Create user dialog** (employee section shown when caller has `employees.manage`):
  - A `Segmented` control "Other / Employee" (default *Other*).
  - *Other*: unchanged.
  - *Employee*: an employee `Combobox` (server search via `searchEmployees` → `GET /api/v1/ems/employees/lookup?q=`, min 2 chars, 250 ms debounce, shows `#code · name` + designation). `createAction` opens an inline *New employee* form (`fullName`, `email`, `phoneNumber`, `designation`, `department`, `dateOfJoining` — no code field, auto-generated; prefills name/email/phone from entered user fields). Choosing an employee that already has users is allowed (D3).
  - UI-driven orchestration on submit:
    1. If creating an inline employee, `POST /api/v1/ems/employees` first and store the returned `employeeId` in state.
    2. `POST /api/v1/users`.
    3. `PUT /api/v1/ems/user-links/{userId}` with `{ employeeId }`.
    - If step 2 fails (e.g., duplicate email), the created employee stays (D4) and retrying reuses the stored `employeeId` without creating a duplicate employee.
- **User sheet** (*Employee* section shown when caller has `employees.manage`):
  - When **linked**: shows employee name, `#employeeCode`, status badge, and an **Unlink** button (with `useConfirm` dialog → `PUT /api/v1/ems/user-links/{userId}` with `{ employeeId: null }`). Per D9, to link to a different employee, the admin unlinks first.
  - When **unlinked (Other)**: shows **Link to employee** (`Combobox` with `searchEmployees` + **Link** button → `PUT /api/v1/ems/user-links/{userId}` with `{ employeeId }`).

### 6.3 Employees page (new, `pages/ems/EmployeesPage.tsx`)
- Template T1 (list) at `/admin/employees` under `SettingsLayout section="access"`, guarded with `RequireRight right="employees.manage"`.
- Columns: code (`#1`, `#2`, …), full name (+ email/phone secondary), designation, department, linked users count, status (`Active` / `Inactive`).
- Filters: search (`code`, `name`, `email`, `designation`, `department`), `isActive` filter chip.
- Create / Edit `ResponsiveDialog`:
  - **Create**: `fullName` (required), `email`, `phoneNumber` (`PhoneInput`), `designation`, `department`, `dateOfJoining`. No code input (auto-generated on save).
  - **Edit**: loads `GET /api/v1/ems/employees/{id}`; displays `employeeCode` read-only, editable fields + `isActive` toggle, and a read-only **Linked users** section listing each linked user's name and email (or empty state *"No linked users"*).

### 6.4 My time tracking (new, `pages/ems/TimeTrackingPage.tsx`)
- Route `/time-tracking`, guarded with `RequireRight right="timetracking.record"`.
- Status card:
  - *Clocked in since 09:12 (2h 14m)* (live elapsed duration updating every minute) or *Not clocked in*.
  - Single primary button: **Time in** or **Time out**, with loading state; errors in an inline alert; success in a toast. No confirm dialog on time-in or time-out.
  - **Today's total** worked duration (excludes `AUTO_DAY_END` entries).
- History `DataTable` with date-range filter (`fromDate` / `toDate`) and pagination:
  - Columns: date (`localDate`), time in, time out, duration (`—` for `AUTO_DAY_END`), status badge (*Open*, *Closed*, or *Auto-closed (needs review)* with warning tone).
- Direct URL visit by a non-employee receives `NOT_AN_EMPLOYEE` from `GET /api/v1/ems/time-tracking/me` and renders a clear empty state (*"Your account isn't linked to an employee record. Ask an admin."*).

### 6.5 Time entries admin (new, `pages/ems/TimeEntriesAdminPage.tsx`)
- Route `/admin/time-entries` under `SettingsLayout section="access"`, guarded with `RequireRight right="timetracking.view_all"`.
- Filters (URL-synced via `useListState`): employee (`Combobox` using `searchEmployees`), date range (`fromDate` / `toDate`), status (`All` / `Open` / `Closed` / `Auto-closed`).
- Columns: employee (`#code · fullName`), date (`localDate`), time in (+ recorded-by user), time out (+ closed-by user for manual), duration (`—` for `AUTO_DAY_END`), status (*Open*, *Closed*, *Auto-closed (needs review)*).

---

## 7. Time tracking behaviour

### 7.1 Flow
1. User opens *Time tracking*. `GET /api/v1/ems/time-tracking/me` lazily closes any expired open entry (`auto_close_at <= now()`) and returns current status + today's total.
2. **Time in**: server resolves user to active employee, lazily closes any expired open entry, checks no open entry, runs `ITimeEntryPolicy`, resolves tenant timezone to compute `(local_date, auto_close_at)`, inserts row with `time_in_at = now()`, `time_in_ip`, `recorded_by_user_id`.
3. **Time out**: server resolves user to employee, lazily closes any expired open entry, finds open entry, runs `ITimeEntryPolicy`, sets `time_out_at = now()`, `time_out_ip`, `closed_by_user_id`, `close_reason = 'MANUAL'`.
4. Repeat any number of times per day (D5). Each pair is a separate row; today's total is the sum of closed `MANUAL` durations with `local_date = today` plus the running open entry (excluding any `AUTO_DAY_END` rows).

### 7.2 Timezone and display
- All timestamps are stored in UTC (`TIMESTAMPTZ`).
- At clock-in, the server resolves `system.tenant_settings.time_zone` (default `'Asia/Kolkata'`) via `ITenantTimeZoneProvider` and stamps `local_date` and `auto_close_at` (next-day `00:00:00` in that timezone, converted to UTC).
- History date filtering (`fromDate` / `toDate`) compares directly against `local_date`, guaranteeing calendar-day consistency regardless of browser timezone.
- UI formats timestamps using `lib/format.ts` with the tenant `timeZone` returned by the API.

### 7.3 Edge cases
- **Forgot to time out.** Open entries are **auto-closed at `auto_close_at`** (7.4), so a forgotten time-out never blocks the next day's time-in.
- **Unlinking a user** runs the lazy per-employee auto-close first, then blocks (`OPEN_TIME_ENTRY_EXISTS`) only if that user still holds an active open entry for the employee.
- **Deactivating an employee** with an open entry: allowed; clock-in is blocked while inactive (`EMPLOYEE_INACTIVE`), and the open entry still auto-closes once `auto_close_at` passes.
- **Two users on one employee** share one clock. `recorded_by_user_id` records who clocked in; `closed_by_user_id` records who manually clocked out.
- **Clock skew**: no client time is trusted.

### 7.4 Auto-close at day end (self-contained in EMS)
- **Rule:** When an open entry reaches `auto_close_at` (next-day `00:00:00.000` in the tenant's timezone, stored as UTC at clock-in), it is closed automatically with:
  - `time_out_at = auto_close_at` (strictly greater than every microsecond timestamp on `local_date`, so `ck_time_entries_out_after_in` can never fail even for a `23:59:59.999500` clock-in)
  - `close_reason = 'AUTO_DAY_END'`
  - `closed_by_user_id = NULL`
  - `time_out_ip = NULL`
- **Worked-hours exclusion (D10):** `AUTO_DAY_END` entries are **excluded** from worked-hours totals and displayed with an *Auto-closed (needs review)* warning badge and `—` duration.
- **Self-contained background worker:** `TimeEntryAutoCloseWorker` (`BackgroundService` in `Ems.Infrastructure`, registered in `AddEmsModule`, following `LoanOutboxDispatcher` hosting pattern) runs every few minutes and executes a single set-based update purely against `ems.time_entries`:
  ```sql
  UPDATE ems.time_entries
  SET time_out_at = auto_close_at,
      close_reason = 'AUTO_DAY_END',
      closed_by_user_id = NULL,
      time_out_ip = NULL
  WHERE time_out_at IS NULL
    AND auto_close_at <= now();
  ```
  - **Zero cross-module calls** (does not call `System` or rely on scoped `ITenantContext`).
  - **Idempotent & catch-up safe:** Even if the API was down for multiple days, every overdue row closes at its own stored `auto_close_at` (the midnight of the day it was opened, not `now()`).
  - **Fast:** Backed by partial index `ix_time_entries_open_auto_close`.
- **Lazy safety net on read & write:** `GetMyTimeStatusQuery`, `ClockInCommand`, `ClockOutCommand`, and `UnlinkUserFromEmployeeCommand` all run the same single-employee `WHERE employee_id = @id AND time_out_at IS NULL AND auto_close_at <= now()` update first, so users never see a stale previous-day *Time out* button even seconds after midnight.
- **Entry spanning midnight:** Not supported in v1. Night work is split at tenant midnight by auto-close, and the employee clocks in again. Shifts (section 11) simply change how `auto_close_at` is calculated at clock-in.

---

## 8. Future: restricting time tracking to the office

Not enforced in v1. The design keeps it cheap to add:

1. **Data is already captured**: `time_in_ip` and `time_out_ip` via `RequestHostResolver.ClientIp`.
2. **One hook**: `ITimeEntryPolicy` in `Ems.Application` with `Task EvaluateAsync(TimeEntryContext ctx, CancellationToken ct)` where `TimeEntryContext` holds `TenantId`, `EmployeeId`, `UserId`, `IpAddress`, and `Action` (`ClockIn` \| `ClockOut`). Default implementation `AllowAllTimeEntryPolicy` is a no-op. `ClockInCommand` and `ClockOutCommand` invoke it before persisting; a denial throws `BusinessRuleException` with code `OUTSIDE_ALLOWED_LOCATION`.
3. **Likely future policy**: a per-tenant `ems.allowed_networks` table (CIDR ranges, label, active flag), a tenant setting "enforce office network for time tracking", and optional per-employee exemptions (remote staff).
4. **Caveats for that phase**: IP checks are weak against VPNs and shared NAT; browser geolocation is an alternative or addition with privacy/consent considerations.

---

## 9. Testing and acceptance

### 9.1 Automated
- New `RCLimit.Modules.Ems.UnitTests`:
  - `TimeEntry` rules: clock-in stamps `local_date` + `auto_close_at`, manual clock-out records `closed_by_user_id`, double clock-out rejected, `time_out_at <= time_in_at` rejected, `AutoCloseAtDayEnd` sets `time_out_at = auto_close_at`, `AUTO_DAY_END`, and `closed_by_user_id = null`.
  - `TenantDayBoundary` tests: `Asia/Kolkata` midnight calculation, `23:59:59.999500` clock-in gets strictly greater `auto_close_at` (next-day `00:00:00.000`), DST-observing timezone test (e.g., `America/New_York`), `AUTO_DAY_END` excluded from worked-hours total.
  - `EmsSchemaTests` modelled on `LoansSchemaTests`: every entity maps to the `ems` schema and no FK crosses schemas.
- `ModuleBoundaryTests` pass without changes (and verify zero modules reference `Ems.*`).
- Migrations `012_tenant_timezone.sql` and `013_ems.sql` apply cleanly on a throwaway database (`run_migrations.ps1 -Database rclimit_test -Reset -Force`) and re-running is a no-op.
- `npm run build` and `npm run lint` pass in `rclimit-ui`.

### 9.2 Acceptance checklist
- [ ] `system.tenant_settings.time_zone` (`012_tenant_timezone.sql`) and `ems` schema with four tables (`013_ems.sql`) exist; `uq_time_entries_open` rejects a second open entry; composite `(tenant_id, employee_id)` FKs enforce tenant isolation.
- [ ] Admin can create and edit employees; `employee_code` auto-generates per tenant starting at `1` (`1`, `2`, `3`, …) and is read-only.
- [ ] Employee edit dialog shows a read-only list of linked users.
- [ ] Users list shows *Employee* or *Other* (via batched `POST /api/v1/ems/user-links/lookup`, with zero Identity → EMS coupling) and degrades cleanly if EMS is unreachable.
- [ ] Creating a user as *Employee*: search and select existing, or create new inline (retaining created `employeeId` on retry), and the user ends up linked.
- [ ] Strict link/unlink works from the user sheet (`USER_ALREADY_LINKED` prevents overwriting an existing link; explicit unlink required before relinking); multiple users can link to the same employee.
- [ ] A linked user with `timetracking.record` sees *Time tracking* in Workspace navigation via `GET /api/v1/ems/me`; a non-employee does not see the nav item and gets a clear empty state if visiting `/time-tracking` directly.
- [ ] A linked user can time in and time out multiple times in a day; history lists every entry with durations and today's total.
- [ ] An entry left open past `auto_close_at` is auto-closed (both by the self-contained background worker and lazily on `GET /ems/time-tracking/me` / `clock-in`) with `time_out_at = auto_close_at`, `close_reason = 'AUTO_DAY_END'`, `closed_by_user_id = null`, excluded from worked-hours totals, and displayed as *Auto-closed (needs review)*.
- [ ] Double time-in while open, time-out while not clocked in, or unlinking with an open entry shows a clear message.
- [ ] `timetracking.view_all` users can access `/admin/time-entries` under Access control and filter all entries by employee, date range, and status; others receive 403.
- [ ] All new screens meet Appendix A of `ui_ux_specification.md`.

---

## 10. Extraction checklist (EMS as a standalone microservice)

Mirrors Section 8 of `docs/Architecture_Module_Boundaries.md`. Because nothing depends on EMS and all EMS endpoints share one prefix, extraction is mechanical:

1. **Database:** Provision an EMS Postgres database, run `013_ems.sql` (and subsequent EMS migrations) on it, migrate the `ems` schema as-is (zero cross-schema FKs), and set `ConnectionStrings:EmsConnection` — no code change needed in `EmsDbContext`.
2. **Host:** Create a thin `RCLimit.Ems.WebApi` host calling `AddEmsModule`, stateless JWT bearer validation (`HasRightHandler`), `TenantMiddleware`, `GlobalExceptionHandler`, and `MapControllers()`.
3. **Identity client:** Replace the in-process `IIdentityModuleApi` registration in `RCLimit.Ems.WebApi` with an HTTP client calling Identity's internal/service endpoints for `ValidateUserExistsAsync` and `GetUsersByIdsAsync` (forwarding tenant + auth headers). Interfaces and handlers stay untouched.
4. **Timezone client:** Replace the in-process `ITenantTimeZoneProvider` registration with a cached HTTP client calling System's tenant-timezone endpoint (or read a gateway-injected `X-Tenant-Timezone` header). `TimeEntryAutoCloseWorker` needs **no** System client at all because `auto_close_at` is stored on `ems.time_entries`.
5. **Reverse calls:** **None.** Identity, System, Loans, Leads, Accounting, and Partners have zero dependencies on EMS.
6. **Gateway:** Route `/api/v1/ems/*` to the EMS service. Route everything else to the existing host. Zero frontend URL changes needed.
7. **Verification:** Run `ModuleBoundaryTests`, `RCLimit.Modules.Ems.UnitTests`, and end-to-end smoke checks across `/api/v1/ems/*` and `UsersPage`.

---

## 11. Later work

- **Shifts:** replace calendar day-end `auto_close_at` calculation with shift end (`AUTO_SHIFT_END`) and support entries spanning midnight.
- **Manual correction & approval workflow:** let employees/admins submit actual clock-out times for `AUTO_DAY_END` entries (`ADMIN_CORRECTION`).
- **Office network / geofence enforcement:** implement `ITimeEntryPolicy` with `ems.allowed_networks` (section 8).
- **Org structure masters:** promote free-text `department` and `designation` to tenant-scoped master tables.
- **Link/unlink audit log:** history table for user-employee assignment changes beyond `created_by`/`created_at`.
- **Notes, reports & CSV export:** expose `time_entries.notes` in UI, add attendance summaries and CSV export following `LoansController`.
- **Leave management & employee bulk import.**
