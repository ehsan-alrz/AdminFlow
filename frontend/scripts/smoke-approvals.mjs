// Approval inbox smoke through the Next.js app: checks /approvals and the inbox
// API for assignment scoping, RBAC, ordering, links, empty/forbidden states and
// dashboard links.
// Requires: API + Next running, and SMOKE_EMAIL / SMOKE_PASSWORD for the admin session.
const app = process.env.APP_URL ?? "http://localhost:3000";
const email = process.env.SMOKE_EMAIL;
const password = process.env.SMOKE_PASSWORD;

const results = [];
function check(name, ok, detail) {
  results.push({ name, ok });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? `  (${detail})` : ""}`);
}

function approvalRows(html) {
  return [
    ...html.matchAll(
      /<tr\b[^>]*data-testid="approval-row"[^>]*>[\s\S]*?<\/tr>/g,
    ),
  ].map((match) => match[0]);
}

function approvalRowHtml(html, id) {
  return (
    approvalRows(html).find((row) =>
      row.includes(`data-transaction-id="${id}"`),
    ) ?? ""
  );
}

function rowAttribute(rowHtml, name) {
  return rowHtml.match(new RegExp(`\\b${name}="([^"]*)"`))?.[1] ?? null;
}

function idsOf(rows) {
  return rows.map((row) => row.id);
}

const anonPage = await fetch(`${app}/approvals`, { redirect: "manual" });
check(
  "anonymous /approvals redirects to /login",
  [302, 303, 307, 308].includes(anonPage.status) &&
    (anonPage.headers.get("location") ?? "").endsWith("/login"),
  `status=${anonPage.status}`,
);

const anonApi = await fetch(`${app}/api/transactions/inbox`);
check(
  "anonymous inbox API is rejected with 401",
  anonApi.status === 401,
  `status=${anonApi.status}`,
);

if (!email || !password) {
  console.log("\nSMOKE_EMAIL / SMOKE_PASSWORD not set: approval inbox checks skipped");
  process.exit(1);
}

async function signIn(candidateEmail, candidatePassword) {
  const response = await fetch(`${app}/api/auth/login`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ email: candidateEmail, password: candidatePassword }),
  });
  const authCookie = (response.headers.getSetCookie?.() ?? []).find((cookie) =>
    cookie.startsWith("adminflow.auth="),
  );
  if (!response.ok || !authCookie) return null;

  return { cookie: authCookie.split(";")[0], user: await response.json() };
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

const admin = await signIn(email, password);
check("admin login succeeds", Boolean(admin));
if (!admin) process.exit(1);

const suffix = Math.floor(Math.random() * 90000) + 10000;
const userPassword = "Passw0rd!";

async function createDepartment(name, code) {
  const { response, body } = await api(admin.cookie, "/api/departments", {
    method: "POST",
    body: JSON.stringify({ name, code }),
  });
  return response.status === 201 ? body : null;
}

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

async function createAdminTransaction(subject) {
  const { response, body } = await api(admin.cookie, "/api/transactions", {
    method: "POST",
    body: JSON.stringify({ subject, body: "Approval inbox smoke body." }),
  });
  return response.status === 201 ? body : null;
}

const deptA = await createDepartment(
  `Smoke Approval Dept A ${suffix}`,
  `SMKAPA${suffix}`,
);
const deptB = await createDepartment(
  `Smoke Approval Dept B ${suffix}`,
  `SMKAPB${suffix}`,
);

const employeeEmail = `smk-appr-emp-${suffix}@example.com`;
const managerAEmail = `smk-appr-mgra-${suffix}@example.com`;
const managerBEmail = `smk-appr-mgrb-${suffix}@example.com`;
const auditorEmail = `smk-appr-aud-${suffix}@example.com`;

const employee = deptA?.id
  ? await createUser(employeeEmail, "Smoke Approval Employee", "Employee", deptA.id)
  : null;
const managerA = deptA?.id
  ? await createUser(
      managerAEmail,
      "Smoke Approval Manager A",
      "DepartmentManager",
      deptA.id,
    )
  : null;
const managerB = deptB?.id
  ? await createUser(
      managerBEmail,
      "Smoke Approval Manager B",
      "DepartmentManager",
      deptB.id,
    )
  : null;
const auditor = await createUser(
  auditorEmail,
  "Smoke Approval Auditor",
  "Auditor",
  null,
);

const employeeSession = employee ? await signIn(employeeEmail, userPassword) : null;
const managerASession = managerA ? await signIn(managerAEmail, userPassword) : null;
const managerBSession = managerB ? await signIn(managerBEmail, userPassword) : null;
const auditorSession = auditor ? await signIn(auditorEmail, userPassword) : null;

check(
  "approval smoke departments and accounts are provisioned and signed in",
  Boolean(
    deptA?.id &&
      deptB?.id &&
      employee &&
      managerA &&
      managerB &&
      auditor &&
      employeeSession &&
      managerASession &&
      managerBSession &&
      auditorSession,
  ),
  `accounts=${Boolean(employee)}/${Boolean(managerA)}/${Boolean(managerB)}/${Boolean(auditor)}`,
);

if (
  deptA?.id &&
  deptB?.id &&
  employeeSession &&
  managerASession &&
  managerBSession &&
  auditorSession
) {
  const adminSubjectOld = `SMK inbox admin old ${suffix}`;
  const adminSubjectNew = `SMK inbox admin new ${suffix}`;
  const adminTxOld = await createAdminTransaction(adminSubjectOld);
  // Keep creation timestamps distinguishable for the newest-first check.
  await new Promise((resolve) => setTimeout(resolve, 20));
  const adminTxNew = await createAdminTransaction(adminSubjectNew);
  check(
    "admin creates two no-department transactions destined for system admin approval",
    Boolean(adminTxOld?.id && adminTxNew?.id) &&
      adminTxOld?.currentStep === "SystemAdminApproval" &&
      adminTxNew?.assignedRole === "SystemAdmin",
    `subjects=${adminSubjectOld}|${adminSubjectNew}`,
  );

  if (adminTxOld?.id && adminTxNew?.id) {
    const adminInbox = await api(admin.cookie, "/api/transactions/inbox");
    const adminRows = Array.isArray(adminInbox.body) ? adminInbox.body : [];
    check(
      "admin inbox returns only assigned admin-step rows newest first",
      adminInbox.response.status === 200 &&
        idsOf(adminRows).indexOf(adminTxNew.id) >= 0 &&
        idsOf(adminRows).indexOf(adminTxNew.id) < idsOf(adminRows).indexOf(adminTxOld.id) &&
        adminRows.every(
          (row) =>
            row.status === "Submitted" &&
            row.currentStep === "SystemAdminApproval" &&
            row.assignedRole === "SystemAdmin" &&
            row.assignedDepartmentId === null &&
            !("body" in row) &&
            !("reviewHistory" in row),
        ),
      `status=${adminInbox.response.status}, rows=${adminRows.length}`,
    );

    const adminInboxPage = await page(admin.cookie, "/approvals");
    const newRow = approvalRowHtml(adminInboxPage.html, adminTxNew.id);
    const oldRow = approvalRowHtml(adminInboxPage.html, adminTxOld.id);
    check(
      "admin /approvals renders inbox rows newest first with step, department and created timestamp",
      adminInboxPage.response.ok &&
        adminInboxPage.html.includes('data-testid="approvals-page"') &&
        !adminInboxPage.html.includes('data-testid="approvals-forbidden"') &&
        Boolean(newRow) &&
        Boolean(oldRow) &&
        adminInboxPage.html.indexOf(adminSubjectNew) <
          adminInboxPage.html.indexOf(adminSubjectOld) &&
        rowAttribute(newRow, "data-step") === "SystemAdminApproval" &&
        newRow.includes("System admin approval") &&
        newRow.includes(">—<") &&
        newRow.includes('data-testid="approval-created"') &&
        newRow.includes(adminTxNew.createdAtUtc) &&
        newRow.includes(`href="/transactions/${adminTxNew.id}"`),
      `status=${adminInboxPage.response.status}`,
    );

    const adminPage = await page(admin.cookie, "/");
    check(
      "admin dashboard links to approvals",
      adminPage.response.ok && adminPage.html.includes('href="/approvals"'),
      `status=${adminPage.response.status}`,
    );
    check(
      "approvals table exposes column header scope and an accessible caption",
      adminInboxPage.response.ok &&
        adminInboxPage.html.includes('scope="col"') &&
        adminInboxPage.html.includes("<caption"),
      `status=${adminInboxPage.response.status}`,
    );

    const employeeSubject = `SMK inbox dept ${suffix}`;
    const employeeCreated = await api(
      employeeSession.cookie,
      "/api/transactions",
      {
        method: "POST",
        body: JSON.stringify({ subject: employeeSubject, body: "Department request." }),
      },
    );
    const deptTx = employeeCreated.response.status === 201 ? employeeCreated.body : null;
    check(
      "employee creates a department transaction assigned to the department manager step",
      Boolean(deptTx?.id) &&
        deptTx?.departmentId === deptA.id &&
        deptTx?.currentStep === "DepartmentManagerReview" &&
        deptTx?.assignedRole === "DepartmentManager" &&
        deptTx?.assignedDepartmentId === deptA.id,
      `status=${employeeCreated.response.status}, step=${deptTx?.currentStep ?? "-"}`,
    );

    if (deptTx?.id) {
      const managerAInbox = await api(managerASession.cookie, "/api/transactions/inbox");
      const managerARows = Array.isArray(managerAInbox.body) ? managerAInbox.body : [];
      check(
        "manager A inbox returns only the department manager-step row for their department",
        managerAInbox.response.status === 200 &&
          managerARows.length === 1 &&
          managerARows[0].id === deptTx.id &&
          managerARows[0].currentStep === "DepartmentManagerReview" &&
          managerARows[0].assignedRole === "DepartmentManager" &&
          managerARows[0].assignedDepartmentId === deptA.id &&
          !managerARows.some((row) => row.id === adminTxOld.id || row.id === adminTxNew.id),
        `status=${managerAInbox.response.status}, rows=${managerARows.length}`,
      );

      const managerAPage = await page(managerASession.cookie, "/approvals");
      const managerARow = approvalRowHtml(managerAPage.html, deptTx.id);
      check(
        "manager A /approvals shows the assigned row with step, department and detail link",
        managerAPage.response.ok &&
          managerAPage.html.includes('data-testid="approvals-page"') &&
          Boolean(managerARow) &&
          rowAttribute(managerARow, "data-step") === "DepartmentManagerReview" &&
          managerARow.includes("Department manager review") &&
          managerARow.includes(deptA.name) &&
          !managerARow.includes(adminSubjectOld) &&
          !managerARow.includes(adminSubjectNew) &&
          managerARow.includes('data-testid="approval-created"') &&
          managerARow.includes(deptTx.createdAtUtc) &&
          managerARow.includes(`href="/transactions/${deptTx.id}"`),
        `status=${managerAPage.response.status}`,
      );

      const managerADetail = await page(
        managerASession.cookie,
        `/transactions/${deptTx.id}`,
      );
      check(
        "approval inbox detail link resolves to the transaction page",
        managerADetail.response.ok &&
          managerADetail.html.includes('data-testid="transaction-subject"') &&
          managerADetail.html.includes(employeeSubject) &&
          managerADetail.html.includes('data-testid="approve-button"'),
        `status=${managerADetail.response.status}`,
      );

      const managerAInboxPageAgainBefore = await page(
        managerASession.cookie,
        "/",
      );
      check(
        "manager dashboard links to approvals",
        managerAInboxPageAgainBefore.response.ok &&
          managerAInboxPageAgainBefore.html.includes('href="/approvals"'),
        `status=${managerAInboxPageAgainBefore.response.status}`,
      );

      const adminInboxBeforeManager = await api(admin.cookie, "/api/transactions/inbox");
      check(
        "admin inbox excludes a transaction still at department manager review",
        adminInboxBeforeManager.response.status === 200 &&
          Array.isArray(adminInboxBeforeManager.body) &&
          !adminInboxBeforeManager.body.some((row) => row.id === deptTx.id),
        `status=${adminInboxBeforeManager.response.status}`,
      );

      const adminPageBeforeManager = await page(admin.cookie, "/approvals");
      check(
        "admin /approvals does not show the manager-step transaction",
        adminPageBeforeManager.response.ok &&
          !adminPageBeforeManager.html.includes(employeeSubject) &&
          !approvalRowHtml(adminPageBeforeManager.html, deptTx.id),
        `status=${adminPageBeforeManager.response.status}`,
      );

      const managerBInbox = await api(managerBSession.cookie, "/api/transactions/inbox");
      check(
        "manager B in another department has an empty inbox",
        managerBInbox.response.status === 200 &&
          Array.isArray(managerBInbox.body) &&
          managerBInbox.body.length === 0,
        `status=${managerBInbox.response.status}`,
      );

      const managerBPage = await page(managerBSession.cookie, "/approvals");
      check(
        "manager B /approvals renders the empty state instead of rows",
        managerBPage.response.ok &&
          managerBPage.html.includes('data-testid="approvals-empty"') &&
          !managerBPage.html.includes('data-testid="approval-row"') &&
          !managerBPage.html.includes(employeeSubject),
        `status=${managerBPage.response.status}`,
      );

      const managerBPanel = await page(managerBSession.cookie, "/");
      check(
        "empty-inbox manager dashboard still links to approvals",
        managerBPanel.response.ok && managerBPanel.html.includes('href="/approvals"'),
        `status=${managerBPanel.response.status}`,
      );

      const managerAApproves = await api(
        managerASession.cookie,
        `/api/transactions/${deptTx.id}/approve`,
        { method: "POST" },
      );
      check(
        "manager A approval moves the transaction to system admin approval",
        managerAApproves.response.status === 200 &&
          managerAApproves.body?.status === "Submitted" &&
          managerAApproves.body?.currentStep === "SystemAdminApproval",
        `status=${managerAApproves.response.status}, step=${managerAApproves.body?.currentStep ?? "-"}`,
      );

      const managerAInboxAfter = await api(
        managerASession.cookie,
        "/api/transactions/inbox",
      );
      check(
        "manager A inbox no longer includes the transaction after approval",
        managerAInboxAfter.response.status === 200 &&
          Array.isArray(managerAInboxAfter.body) &&
          managerAInboxAfter.body.length === 0,
        `status=${managerAInboxAfter.response.status}`,
      );

      const managerAPageAfter = await page(managerASession.cookie, "/approvals");
      check(
        "manager A /approvals switches to the empty state after approval",
        managerAPageAfter.response.ok &&
          managerAPageAfter.html.includes('data-testid="approvals-empty"') &&
          !managerAPageAfter.html.includes('data-testid="approval-row"'),
        `status=${managerAPageAfter.response.status}`,
      );

      const adminInboxAfter = await api(admin.cookie, "/api/transactions/inbox");
      const adminRowsAfter = Array.isArray(adminInboxAfter.body)
        ? adminInboxAfter.body
        : [];
      check(
        "admin inbox gains the approved department transaction at the admin step",
        adminInboxAfter.response.status === 200 &&
          idsOf(adminRowsAfter)[0] === deptTx.id &&
          adminRowsAfter[0].currentStep === "SystemAdminApproval" &&
          adminRowsAfter[0].assignedRole === "SystemAdmin" &&
          adminRowsAfter[0].assignedDepartmentId === null &&
          adminRowsAfter.some((row) => row.id === adminTxOld.id) &&
          adminRowsAfter.some((row) => row.id === adminTxNew.id),
        `status=${adminInboxAfter.response.status}, rows=${adminRowsAfter.length}`,
      );

      const adminPageAfter = await page(admin.cookie, "/approvals");
      const promotedRow = approvalRowHtml(adminPageAfter.html, deptTx.id);
      check(
        "admin /approvals shows the promoted row with admin step, department and link",
        adminPageAfter.response.ok &&
          Boolean(promotedRow) &&
          rowAttribute(promotedRow, "data-step") === "SystemAdminApproval" &&
          promotedRow.includes("System admin approval") &&
          promotedRow.includes(deptA.name) &&
          promotedRow.includes(deptTx.createdAtUtc) &&
          promotedRow.includes(`href="/transactions/${deptTx.id}"`) &&
          adminPageAfter.html.indexOf(employeeSubject) <
            adminPageAfter.html.indexOf(adminSubjectNew),
        `status=${adminPageAfter.response.status}`,
      );

      const adminDetail = await page(admin.cookie, `/transactions/${deptTx.id}`);
      check(
        "admin approval inbox link resolves to the transaction with review actions",
        adminDetail.response.ok &&
          adminDetail.html.includes(employeeSubject) &&
          adminDetail.html.includes('data-testid="approve-button"') &&
          adminDetail.html.includes('data-testid="reject-button"'),
        `status=${adminDetail.response.status}`,
      );
    }

    const employeeInbox = await api(employeeSession.cookie, "/api/transactions/inbox");
    check(
      "employee inbox API is rejected with 403",
      employeeInbox.response.status === 403,
      `status=${employeeInbox.response.status}`,
    );

    const employeeApprovalsPage = await page(employeeSession.cookie, "/approvals");
    check(
      "employee /approvals renders the forbidden state instead of rows",
      employeeApprovalsPage.response.ok &&
        employeeApprovalsPage.html.includes('data-testid="approvals-forbidden"') &&
        !employeeApprovalsPage.html.includes('data-testid="approvals-page"') &&
        !employeeApprovalsPage.html.includes('data-testid="approval-row"'),
      `status=${employeeApprovalsPage.response.status}`,
    );

    const employeeDashboard = await page(employeeSession.cookie, "/");
    check(
      "employee dashboard does not link to approvals",
      employeeDashboard.response.ok &&
        !employeeDashboard.html.includes('href="/approvals"'),
      `status=${employeeDashboard.response.status}`,
    );

    const auditorInbox = await api(auditorSession.cookie, "/api/transactions/inbox");
    check(
      "auditor inbox API is rejected with 403",
      auditorInbox.response.status === 403,
      `status=${auditorInbox.response.status}`,
    );

    const auditorApprovalsPage = await page(auditorSession.cookie, "/approvals");
    check(
      "auditor /approvals renders the forbidden state instead of rows",
      auditorApprovalsPage.response.ok &&
        auditorApprovalsPage.html.includes('data-testid="approvals-forbidden"') &&
        !auditorApprovalsPage.html.includes('data-testid="approvals-page"') &&
        !auditorApprovalsPage.html.includes('data-testid="approval-row"'),
      `status=${auditorApprovalsPage.response.status}`,
    );

    const auditorDashboard = await page(auditorSession.cookie, "/");
    check(
      "auditor dashboard does not link to approvals",
      auditorDashboard.response.ok &&
        !auditorDashboard.html.includes('href="/approvals"'),
      `status=${auditorDashboard.response.status}`,
    );
  }
}

// Leave the smoke departments deactivated; verification removes smk% rows by SQL.
for (const department of [deptA, deptB]) {
  if (department?.id) {
    await api(admin.cookie, `/api/departments/${department.id}/deactivate`, {
      method: "POST",
    });
  }
}

const failed = results.filter((result) => !result.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
