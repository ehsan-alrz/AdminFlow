// Audit log smoke through the Next.js app: performs audited user and transaction
// mutations, then checks the API/page for permitted readers (admin, auditor) and
// the permission notice for others (employee).
// Requires: API + Next running, and SMOKE_EMAIL / SMOKE_PASSWORD for the admin session.
const app = process.env.APP_URL ?? "http://localhost:3000";
const email = process.env.SMOKE_EMAIL;
const password = process.env.SMOKE_PASSWORD;

const results = [];
function check(name, ok, detail) {
  results.push({ name, ok });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? `  (${detail})` : ""}`);
}

const anonPage = await fetch(`${app}/audit-logs`, { redirect: "manual" });
check(
  "anonymous /audit-logs redirects to /login",
  [302, 303, 307, 308].includes(anonPage.status) &&
    (anonPage.headers.get("location") ?? "").endsWith("/login"),
  `status=${anonPage.status}`,
);

const anonApi = await fetch(`${app}/api/audit-logs`);
check(
  "anonymous audit log API is rejected with 401",
  anonApi.status === 401,
  `status=${anonApi.status}`,
);

if (!email || !password) {
  console.log("SMOKE_EMAIL / SMOKE_PASSWORD not set: audit log checks skipped");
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

async function page(cookie, path) {
  const response = await fetch(`${app}${path}`, {
    headers: { cookie },
    redirect: "manual",
  });
  return { response, html: response.ok ? await response.text() : "" };
}

const admin = await login(email, password);
check("admin login succeeds", Boolean(admin));
if (!admin) process.exit(1);

const suffix = Math.floor(Math.random() * 90000) + 10000;
const userPassword = "Passw0rd!";

const departmentResult = await api(admin.cookie, "/api/departments", {
  method: "POST",
  body: JSON.stringify({ name: `Smoke Audit Dept ${suffix}`, code: `SMKAD${suffix}` }),
});
const department = departmentResult.response.status === 201 ? departmentResult.body : null;

async function createUser(userEmail, fullName, role, departmentId) {
  const { response, body } = await api(admin.cookie, "/api/users", {
    method: "POST",
    body: JSON.stringify({
      email: userEmail,
      fullName,
      password: userPassword,
      role,
      departmentId,
    }),
  });
  return response.status === 201 ? body : null;
}

const employeeEmail = `smk-audit-emp-${suffix}@example.com`;
const auditorEmail = `smk-audit-aud-${suffix}@example.com`;
const targetEmail = `smk-audit-target-${suffix}@example.com`;

const employee = await createUser(employeeEmail, "Smoke Audit Employee", "Employee", department?.id);
const auditor = await createUser(auditorEmail, "Smoke Audit Auditor", "Auditor", null);
const target = await createUser(targetEmail, "Smoke Audit Target", "Employee", department?.id);
check(
  "admin provisions a smoke department plus employee, auditor and target accounts",
  Boolean(department?.id) && Boolean(employee) && Boolean(auditor) && Boolean(target),
  `statuses=${departmentResult.response.status}`,
);

if (department && employee && auditor && target) {
  const employeeSession = await login(employeeEmail, userPassword);
  const auditorSession = await login(auditorEmail, userPassword);
  check(
    "the smoke employee and auditor accounts can sign in",
    Boolean(employeeSession) && Boolean(auditorSession),
  );

  const updated = await api(admin.cookie, `/api/users/${target.id}`, {
    method: "PUT",
    body: JSON.stringify({
      fullName: "Smoke Audit Target Edited",
      role: "Employee",
      departmentId: department.id,
    }),
  });
  const deactivated = await api(admin.cookie, `/api/users/${target.id}/deactivate`, {
    method: "POST",
  });
  check(
    "admin updates and deactivates the target account",
    updated.response.status === 200 && deactivated.response.status === 200,
    `statuses=${updated.response.status}/${deactivated.response.status}`,
  );

  const transactionSubject = `SMK audit tx ${suffix}`;
  const createdTransaction = await api(admin.cookie, "/api/transactions", {
    method: "POST",
    body: JSON.stringify({ subject: transactionSubject, body: "Smoke audit body." }),
  });
  const transaction = createdTransaction.response.status === 201 ? createdTransaction.body : null;
  const approved = transaction
    ? await api(admin.cookie, `/api/transactions/${transaction.id}/approve`, { method: "POST" })
    : null;
  check(
    "admin creates and approves a smoke transaction",
    Boolean(transaction?.id) && approved?.response.status === 200,
    `statuses=${createdTransaction.response.status}/${approved?.response.status ?? "-"}`,
  );

  if (transaction && approved) {
    const adminLogs = await api(admin.cookie, "/api/audit-logs");
    const entries = Array.isArray(adminLogs.body) ? adminLogs.body : [];
    const findEntry = (action, entityId) =>
      entries.find((entry) => entry.action === action && entry.entityId === entityId);

    const expected = [
      ["user.created", target.id, "User", targetEmail],
      ["user.updated", target.id, "User", targetEmail],
      ["user.deactivated", target.id, "User", targetEmail],
      ["transaction.created", transaction.id, "Transaction", transactionSubject],
      ["transaction.approved", transaction.id, "Transaction", transactionSubject],
    ];
    const found = expected.map(([action, entityId]) => findEntry(action, entityId));
    check(
      "API records each audited action for its entity and actor",
      adminLogs.response.status === 200 &&
        found.every(
          (entry, index) =>
            Boolean(entry) &&
            entry.actorEmail === admin.user.email &&
            entry.entityType === expected[index][2] &&
            entry.summary.includes(expected[index][3]),
        ),
      `status=${adminLogs.response.status}, entries=${entries.length}`,
    );
    check(
      "audit summaries never include the password",
      found.every((entry) => Boolean(entry) && !JSON.stringify(entry).includes(userPassword)),
    );
    check(
      "audit timestamps are serialized as UTC",
      found.every(
        (entry) => typeof entry?.occurredAtUtc === "string" && entry.occurredAtUtc.endsWith("Z"),
      ),
    );

    const times = entries.map((entry) => Date.parse(entry.occurredAtUtc));
    check(
      "API lists audit entries newest first",
      entries.length > 0 && times.every((time, index) => index === 0 || time <= times[index - 1]),
      `entries=${entries.length}`,
    );
    const order = found.map((entry) => entries.indexOf(entry));
    // `expected` is chronological (oldest first), so newest-first entries give descending positions.
    check(
      "recently recorded mutations appear newest first",
      order.every((position, index) => position >= 0 && (index === 0 || position < order[index - 1])),
      `positions=${order.join(",")}`,
    );

    const adminPage = await page(admin.cookie, "/audit-logs");
    check(
      "admin audit log page renders newest-first entries with actor and action",
      adminPage.response.ok &&
        adminPage.html.includes('data-testid="audit-logs-page"') &&
        adminPage.html.includes(targetEmail) &&
        adminPage.html.includes(transactionSubject) &&
        adminPage.html.includes("transaction.approved") &&
        adminPage.html.includes("user.deactivated") &&
        adminPage.html.includes(admin.user.email) &&
        /\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC/.test(adminPage.html) &&
        !adminPage.html.includes('data-testid="audit-logs-forbidden"'),
      `status=${adminPage.response.status}`,
    );

    const adminDashboard = await page(admin.cookie, "/");
    check(
      "admin dashboard links to the audit log",
      adminDashboard.response.ok && adminDashboard.html.includes('href="/audit-logs"'),
      `status=${adminDashboard.response.status}`,
    );

    if (auditorSession) {
      const auditorLogs = await api(auditorSession.cookie, "/api/audit-logs");
      const auditorEntries = Array.isArray(auditorLogs.body) ? auditorLogs.body : [];
      check(
        "auditor can read the audit log API",
        auditorLogs.response.status === 200 &&
          auditorEntries.some((entry) => entry.action === "user.deactivated" && entry.entityId === target.id),
        `status=${auditorLogs.response.status}`,
      );

      const auditorPage = await page(auditorSession.cookie, "/audit-logs");
      check(
        "auditor audit log page renders the entries",
        auditorPage.response.ok &&
          auditorPage.html.includes('data-testid="audit-logs-page"') &&
          auditorPage.html.includes(targetEmail) &&
          !auditorPage.html.includes('data-testid="audit-logs-forbidden"'),
        `status=${auditorPage.response.status}`,
      );

      const auditorDashboard = await page(auditorSession.cookie, "/");
      check(
        "auditor dashboard links to the audit log",
        auditorDashboard.response.ok && auditorDashboard.html.includes('href="/audit-logs"'),
        `status=${auditorDashboard.response.status}`,
      );
    }

    if (employeeSession) {
      const employeeLogs = await api(employeeSession.cookie, "/api/audit-logs");
      check(
        "employee gets 403 from the audit log API",
        employeeLogs.response.status === 403,
        `status=${employeeLogs.response.status}`,
      );

      const employeePage = await page(employeeSession.cookie, "/audit-logs");
      check(
        "employee audit log page shows the permission notice instead of entries",
        employeePage.response.ok &&
          employeePage.html.includes('data-testid="audit-logs-forbidden"') &&
          !employeePage.html.includes('data-testid="audit-logs-page"') &&
          !employeePage.html.includes('data-testid="audit-log-row"'),
        `status=${employeePage.response.status}`,
      );

      const employeeDashboard = await page(employeeSession.cookie, "/");
      check(
        "employee dashboard does not link to the audit log",
        employeeDashboard.response.ok &&
          !employeeDashboard.html.includes('href="/audit-logs"'),
        `status=${employeeDashboard.response.status}`,
      );
    }
  }
}

// Leave the smoke department deactivated; verification removes smk% rows by SQL.
if (department?.id) {
  await api(admin.cookie, `/api/departments/${department.id}/deactivate`, { method: "POST" });
}

const failed = results.filter((result) => !result.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
