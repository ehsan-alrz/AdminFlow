# AdminFlow — Backend Tasks

> **Working agreement**
> - This file and [`frontend-tasks.md`](./frontend-tasks.md) are the single source of truth for what we build next.
> - Every feature gets one shared task number across both files. Each file describes **only its own layer**; when a layer has no work, it says so explicitly.
> - A task must be written in **both** files before implementation starts.
> - Before a task is closed, the **next** task is written in both files.
> - Status values: `Not started`, `In progress`, `Blocked`, `Done`.
> - Definition of done: code + tests + clean build/lint + verification evidence recorded here + commit hash in the Done log.
> - Scope changes require a new task entry — no silent extra work inside the current task.

## Task #1 — Upgrade ASP.NET Core Identity packages to 10.0.16

**Status:** Not started
**Layer:** Backend only — no frontend work (see `frontend-tasks.md` #1)
**Priority:** High (security)

### Goal

Remove the `NU1902` / `NU1903` vulnerability warnings by moving off `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and the transitive `Microsoft.Extensions.Identity.Core` at `10.0.8`.

| Advisory | Severity | Affected | Patched |
| --- | --- | --- | --- |
| GHSA-47j5-f64q-w7xc | Moderate | `>= 10.0.0, <= 10.0.15` | `10.0.16` |
| GHSA-fq9x-gv3c-8fxr | High | `>= 10.0.0, <= 10.0.15` | `10.0.16` |

Both fixes stay inside the `10.0` line — upgrading to `11.x` is **not** required and is out of scope.

### Steps

- [ ] Bump `Microsoft.AspNetCore.Identity.EntityFrameworkCore` from `10.0.8` to `10.0.16` in `backend/src/AdminFlow.Infrastructure/AdminFlow.Infrastructure.csproj`.
- [ ] Run `dotnet restore` and confirm the transitive `Microsoft.Extensions.Identity.Core` resolves to `10.0.16`.
- [ ] `dotnet build backend/AdminFlow.slnx` → 0 errors, and no `NU1902` / `NU1903` warnings left (`NU1900` is a transient nuget.org network error and is not a project defect).
- [ ] `dotnet test backend/AdminFlow.slnx` → 19/19 passing.
- [ ] Start the API and verify cookie login/logout still works (`npm run smoke` from `frontend`, with and without credentials).
- [ ] Fill the Done log entry, then write Task #3 in both files.

### Done when

- No `NU1902` / `NU1903` warnings in build output.
- Build succeeds, all tests pass, authentication still verified end to end.
- Commit recorded in the Done log below.

---

## Task #2 — Departments management API (CRUD + permission enforcement)

**Status:** Not started (starts after #1)
**Layer:** Backend — paired with `frontend-tasks.md` #2
**Priority:** Normal

### Goal

Expose complete department management over the API, protected by the existing RBAC model, so the frontend can list, create, edit and (de)activate departments.

### Scope

- **Domain:** reuse `Department` (`Name`, `Code` unique, `IsActive`, activate/deactivate). No domain changes expected.
- **Application:**
  - DTOs: `DepartmentDto`, `CreateDepartmentRequest`, `UpdateDepartmentRequest`.
  - `IDepartmentService` with: `GetAllAsync`, `GetByIdAsync`, `CreateAsync`, `UpdateAsync`, `SetActiveAsync`.
  - Validation: required name (max length), required code (max length), unique code (case-insensitive), friendly error for duplicates.
  - Result type that distinguishes `NotFound`, `Conflict` (duplicate code) and `Validation` failures instead of throwing for expected cases.
- **Persistence:** queries through `AppDbContext`; unique index on `Code` already exists.
- **API — `DepartmentsController` at `/api/departments`:**
  - `GET /api/departments` — any authenticated user.
  - `GET /api/departments/{id}` — any authenticated user.
  - `POST /api/departments` — requires `departments.manage`.
  - `PUT /api/departments/{id}` — requires `departments.manage`.
  - `POST /api/departments/{id}/activate` and `/deactivate` — requires `departments.manage`.
- **Authorization plumbing:**
  - Add a permission requirement (`RequirePermissionAttribute` + handler) that resolves the caller's roles to permissions through `RolePolicy`, so endpoints do not hardcode role names.
  - Verify `401` for anonymous and `403` for authenticated users without the permission.
- **Tests:**
  - Unit tests for `DepartmentService`: create, duplicate code, update, not found, deactivate/activate.
  - Unit tests for the permission requirement (allowed vs denied).
  - Architecture tests must stay green (no cross-layer references added).

### Out of scope

Pagination beyond a simple list, soft delete, audit logging, department assignment of users (separate task).

### Done when

- All endpoints implemented and documented in OpenAPI.
- Unit tests added and passing; full suite green; build clean.
- Anonymous → 401, wrong permission → 403, valid write → 200/201 verified with real requests.
- Commit recorded, next task written in both files.

---

## Backlog (not scheduled)

- Transactions and correspondence domain model + API.
- Fixed workflow / approval engine and assignment.
- Attachments, comments, notifications.
- Reports and statistics endpoints.
- Audit logs.
- Endpoint-level integration tests (`WebApplicationFactory`).
- Real server-side logout (security stamp rotation) instead of cookie-only sign-out.

## Done log

| # | Task | Commits |
| --- | --- | --- |
| #0 | Cookie authentication, RBAC in Domain, role + first admin seeding, login page, protected dashboard, auth smoke test | `8a3c15a`, `8cc84d6`, `d8cc706`, `f6eb0c0` |
