# AdminFlow — Frontend Tasks

> **Working agreement**
> - This file and [`backend-tasks.md`](./backend-tasks.md) are the single source of truth for what we build next.
> - Every feature gets one shared task number across both files. Each file describes **only its own layer**; when a layer has no work, it says so explicitly.
> - A task must be written in **both** files before implementation starts.
> - Before a task is closed, the **next** task is written in both files.
> - Status values: `Not started`, `In progress`, `Blocked`, `Done`.
> - Definition of done: code + tests + clean build/lint + verification evidence recorded here + commit hash in the Done log.
> - Scope changes require a new task entry — no silent extra work inside the current task.

## Task #1 — Upgrade ASP.NET Core Identity packages to 10.0.16

**Status:** Done
**Layer:** Backend only (see `backend-tasks.md` #1)

### Notes

- No file in `frontend/` changed.
- Verified after the backend upgrade: `npm run smoke` → 6/6 checks passing (redirect, wrong credentials, login + cookie, dashboard render, logout, `/login` redirect for signed-in users).
- Remaining host-level item lives in `backend-tasks.md` #1 (ASP.NET Core runtime 10.0.15 → 10.0.16).

---

## Task #2 — Departments management UI

**Status:** Not started (starts after backend #2 is available)
**Layer:** Frontend — paired with `backend-tasks.md` #2
**Priority:** Normal

### Goal

Give administrators a working departments screen backed by the new `/api/departments` endpoints, with the UI respecting the caller's permissions.

### Scope

- **Server-side API client** — `src/lib/departments.ts`:
  - `listDepartments()`, `getDepartment(id)` following the pattern of `src/lib/auth.ts`: forward the session cookie, `cache: "no-store"`, return `null`/empty on failure.
  - Types: `Department`, `CreateDepartmentInput`, `UpdateDepartmentInput`.
- **Page** — `src/app/departments/page.tsx`:
  - Server component; `redirect("/login")` when there is no session (same guard as the dashboard).
  - Table with: code, name, active state, actions.
  - Empty state and API-error state.
- **Forms** — `src/components/department-form.tsx` (client):
  - Create and edit in one component; submit to `/api/departments` through the existing rewrite.
  - Show field validation errors, duplicate code (`409`) and forbidden (`403`) distinctly.
- **Actions** — activate/deactivate buttons wired to the endpoints, with optimistic or refresh-after-write behaviour.
- **Permission gating:** hide/disable create, edit and (de)activate controls unless `departments.manage` is present in `user.permissions`; reads remain available to any signed-in user.
- **Navigation:** add a departments link on the dashboard for discoverable access.
- **Verification** — extend the smoke script (`scripts/smoke-auth.mjs` or a new `scripts/smoke-departments.mjs`):
  - anonymous `GET /departments` redirects to `/login`;
  - signed-in listing renders seeded/created departments;
  - create + update + deactivate round trip works with a `departments.manage` account;
  - a user without the permission gets `403` from the API and no action controls in the UI.

### Out of scope

Pagination UI, search/filter, bulk actions, department user assignment, drag-and-drop ordering.

### Done when

- Page and forms work end to end against the real API.
- `npm run build` and `npx eslint .` are clean.
- Smoke checks pass and their output is recorded in the Done log entry.
- Commit recorded, next task written in both files.

---

## Backlog (not scheduled)

- Transactions list/detail, correspondence screens.
- Workflow/approval inbox and assignment views.
- Attachments upload/preview, comments, notifications.
- Reports and dashboards.
- Audit log viewer.
- Frontend test infrastructure (Vitest + React Testing Library) — needs a decision, not yet approved.
- Refine the `/login` experience (redirect target, remember-me, error copy).

## Done log

| # | Task | Commits |
| --- | --- | --- |
| #1 | Identity package upgrade — no frontend changes, auth smoke verified | — (backend `58c42fe`) |
| #0 | Login page, API client, `/api` rewrite proxy, session-aware dashboard, sign-out, auth smoke script | `f6eb0c0` |
