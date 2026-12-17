// User lifecycle smoke through the Next.js app: edit a created account's assignment,
// deactivate it, prove its credentials and existing session stop working, then reactivate.
// Requires: API + Next running, and SMOKE_EMAIL / SMOKE_PASSWORD for the admin session.
const app = process.env.APP_URL ?? "http://localhost:3000";
const email = process.env.SMOKE_EMAIL;
const password = process.env.SMOKE_PASSWORD;

const results = [];
function check(name, ok, detail) {
  results.push({ name, ok });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? `  (${detail})` : ""}`);
}

if (!email || !password) {
  console.log("SMOKE_EMAIL / SMOKE_PASSWORD not set: lifecycle checks skipped");
  process.exit(1);
}

async function login(candidateEmail, candidatePassword) {
  const response = await fetch(`${app}/api/auth/login`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ email: candidateEmail, password: candidatePassword }),
  });
  const authCookie = (response.headers.getSetCookie?.() ?? []).find((cookie) =>
    cookie.startsWith("adminflow.auth="),
  );
  if (!response.ok || !authCookie) return null;

  return {
    cookie: authCookie.split(";")[0],
    user: await response.json(),
  };
}

async function api(cookie, path, options = {}) {
  const response = await fetch(`${app}${path}`, {
    ...options,
    headers: {
      ...(cookie ? { cookie } : {}),
      ...(options.body ? { "content-type": "application/json" } : {}),
    },
  });
  const body = response.headers.get("content-type")?.includes("application/json")
    ? await response.json().catch(() => null)
    : null;
  return { response, body };
}

async function usersPage(cookie) {
  const response = await fetch(`${app}/users`, {
    headers: { cookie },
    redirect: "manual",
  });
  return { response, html: response.ok ? await response.text() : "" };
}

function statusMatches(html, userId, status) {
  return new RegExp(`data-testid="user-status-${userId}"[^>]*>${status}<`).test(html);
}

function ownToggleIsDisabled(html, userId) {
  const match = html.match(
    new RegExp(`<button[^>]*data-testid="toggle-user-${userId}"[^>]*>`),
  );
  return Boolean(match) && /\bdisabled\b/.test(match[0]);
}

const admin = await login(email, password);
check("admin login succeeds", Boolean(admin));

if (!admin) {
  process.exit(1);
}

const suffix = Math.floor(Math.random() * 90000) + 10000;
const userPassword = "Passw0rd!";
const departmentResponse = await api(admin.cookie, "/api/departments", {
  method: "POST",
  body: JSON.stringify({
    name: `Smoke Lifecycle Dept ${suffix}`,
    code: `SMKL${suffix}`,
  }),
});
const department = departmentResponse.response.status === 201 ? departmentResponse.body : null;

const userEmail = `smk-life-${suffix}@example.com`;
const createdResponse = await api(admin.cookie, "/api/users", {
  method: "POST",
  body: JSON.stringify({
    email: userEmail,
    fullName: "Smoke Lifecycle User",
    password: userPassword,
    role: "Employee",
    departmentId: department?.id ?? null,
  }),
});
const user = createdResponse.response.status === 201 ? createdResponse.body : null;
check(
  "admin creates a smoke department and employee account",
  Boolean(department?.id) && Boolean(user?.id),
  `statuses=${departmentResponse.response.status}/${createdResponse.response.status}`,
);

if (department && user) {
  const initialSession = await login(userEmail, userPassword);
  check(
    "the new employee can sign in",
    Boolean(initialSession?.cookie) && initialSession?.user?.roles?.includes("Employee"),
  );

  const updated = await api(admin.cookie, `/api/users/${user.id}`, {
    method: "PUT",
    body: JSON.stringify({
      fullName: "Smoke Lifecycle Manager",
      role: "DepartmentManager",
      departmentId: department.id,
    }),
  });
  check(
    "admin updates full name, role and department",
    updated.response.status === 200 &&
      updated.body?.id === user.id &&
      updated.body?.email === userEmail &&
      updated.body?.fullName === "Smoke Lifecycle Manager" &&
      updated.body?.role === "DepartmentManager" &&
      updated.body?.departmentId === department.id &&
      updated.body?.departmentName === department.name &&
      updated.body?.isActive === true,
    `status=${updated.response.status}, role=${updated.body?.role ?? "-"}`,
  );

  const updatedPage = await usersPage(admin.cookie);
  check(
    "users page shows the edited assignment with row actions",
    updatedPage.response.ok &&
      updatedPage.html.includes("Smoke Lifecycle Manager") &&
      updatedPage.html.includes("DepartmentManager") &&
      updatedPage.html.includes(department.name) &&
      updatedPage.html.includes(`data-testid="edit-user-${user.id}"`) &&
      updatedPage.html.includes(`data-testid="toggle-user-${user.id}"`),
    `status=${updatedPage.response.status}`,
  );
  check(
    "the signed-in admin's own toggle is disabled",
    ownToggleIsDisabled(updatedPage.html, admin.user.id),
    ownToggleIsDisabled(updatedPage.html, admin.user.id)
      ? undefined
      : "toggle not found or enabled",
  );

  if (initialSession) {
    const staleSession = await api(initialSession.cookie, "/api/auth/me");
    check(
      "changing a role invalidates the previous session",
      staleSession.response.status === 401,
      `status=${staleSession.response.status}`,
    );
  }

  const managerSession = await login(userEmail, userPassword);
  check(
    "the updated account signs in with its new role",
    Boolean(managerSession?.cookie) &&
      managerSession?.user?.roles?.includes("DepartmentManager"),
  );

  const deactivated = await api(admin.cookie, `/api/users/${user.id}/deactivate`, {
    method: "POST",
  });
  check(
    "admin deactivates the account",
    deactivated.response.status === 200 && deactivated.body?.isActive === false,
    `status=${deactivated.response.status}, isActive=${deactivated.body?.isActive}`,
  );

  const inactivePage = await usersPage(admin.cookie);
  check(
    "users page shows the Inactive badge",
    inactivePage.response.ok && statusMatches(inactivePage.html, user.id, "Inactive"),
    `status=${inactivePage.response.status}`,
  );

  const blockedLogin = await api(null, "/api/auth/login", {
    method: "POST",
    body: JSON.stringify({ email: userEmail, password: userPassword }),
  });
  check(
    "the deactivated account cannot sign in",
    blockedLogin.response.status === 401,
    `status=${blockedLogin.response.status}`,
  );

  if (managerSession) {
    const existingSession = await api(managerSession.cookie, "/api/auth/me");
    check(
      "the deactivated account's existing session no longer resolves a user",
      existingSession.response.status === 401,
      `status=${existingSession.response.status}`,
    );

    const existingSessionApi = await api(managerSession.cookie, "/api/users");
    check(
      "the deactivated account's existing session is rejected by protected APIs",
      existingSessionApi.response.status === 401,
      `status=${existingSessionApi.response.status}`,
    );
  }

  const reactivated = await api(admin.cookie, `/api/users/${user.id}/activate`, {
    method: "POST",
  });
  check(
    "admin reactivates the account",
    reactivated.response.status === 200 && reactivated.body?.isActive === true,
    `status=${reactivated.response.status}, isActive=${reactivated.body?.isActive}`,
  );

  if (managerSession) {
    const staleAfterReactivate = await api(managerSession.cookie, "/api/auth/me");
    check(
      "reactivation does not revive the old session cookie",
      staleAfterReactivate.response.status === 401,
      `status=${staleAfterReactivate.response.status}`,
    );
  }

  const activePage = await usersPage(admin.cookie);
  check(
    "users page shows the account active again",
    activePage.response.ok && statusMatches(activePage.html, user.id, "Active"),
    `status=${activePage.response.status}`,
  );

  const restoredSession = await login(userEmail, userPassword);
  check(
    "the reactivated account can sign in again",
    Boolean(restoredSession?.cookie) &&
      restoredSession?.user?.roles?.includes("DepartmentManager"),
  );

  if (restoredSession) {
    const forbiddenUpdate = await api(restoredSession.cookie, `/api/users/${user.id}`, {
      method: "PUT",
      body: JSON.stringify({
        fullName: "Self Granted Admin",
        role: "SystemAdmin",
        departmentId: null,
      }),
    });
    check(
      "a non-admin cannot update accounts",
      forbiddenUpdate.response.status === 403,
      `status=${forbiddenUpdate.response.status}`,
    );
  }

  const selfDeactivation = await api(admin.cookie, `/api/users/${admin.user.id}/deactivate`, {
    method: "POST",
  });
  check(
    "the admin cannot deactivate their own account",
    selfDeactivation.response.status === 409,
    `status=${selfDeactivation.response.status}`,
  );

  const missingUser = await api(admin.cookie, `/api/users/${crypto.randomUUID()}/activate`, {
    method: "POST",
  });
  check(
    "activating an unknown account returns 404",
    missingUser.response.status === 404,
    `status=${missingUser.response.status}`,
  );
}

if (department?.id) {
  await api(admin.cookie, `/api/departments/${department.id}/deactivate`, {
    method: "POST",
  });
}

const failed = results.filter((result) => !result.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
