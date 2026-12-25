// Cross-role scope smoke through the Next.js app: creates real Employee and
// DepartmentManager accounts through the admin API and checks what each can see and do.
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
  console.log("SMOKE_EMAIL / SMOKE_PASSWORD not set: cross-role checks skipped");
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
      cookie,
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

function workflowStepTag(html, step) {
  const pattern = new RegExp(
    `<li\\b[^>]*data-testid="workflow-step"[^>]*data-step="${step}"[^>]*>`,
  );
  return html.match(pattern)?.[0] ?? "";
}

function workflowStepState(html, step) {
  return workflowStepTag(html, step).match(/\bdata-state="([^"]*)"/)?.[1] ?? null;
}

function reviewHistoryRows(html) {
  return [...html.matchAll(/<li\b[^>]*data-testid="review-history-row"[^>]*>/g)].map(
    (match) => match[0],
  );
}

const admin = await login(email, password);
check("admin login succeeds", Boolean(admin));
if (!admin) process.exit(1);

const suffix = Math.floor(Math.random() * 90000) + 10000;
const userPassword = "Passw0rd!";

const deptA = await api(admin.cookie, "/api/departments", {
  method: "POST",
  body: JSON.stringify({ name: `Smoke Dept A ${suffix}`, code: `SMKA${suffix}` }),
});
const deptB = await api(admin.cookie, "/api/departments", {
  method: "POST",
  body: JSON.stringify({ name: `Smoke Dept B ${suffix}`, code: `SMKB${suffix}` }),
});
const deptABody = deptA.response.status === 201 ? deptA.body : null;
const deptBBody = deptB.response.status === 201 ? deptB.body : null;

const employeeEmail = `smk-emp-${suffix}@example.com`;
const managerAEmail = `smk-mgra-${suffix}@example.com`;
const managerBEmail = `smk-mgrb-${suffix}@example.com`;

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

const employee = await createUser(employeeEmail, "Smoke Employee", "Employee", deptABody?.id);
const managerA = await createUser(
  managerAEmail,
  "Smoke Manager A",
  "DepartmentManager",
  deptABody?.id,
);
const managerB = await createUser(
  managerBEmail,
  "Smoke Manager B",
  "DepartmentManager",
  deptBBody?.id,
);
check(
  "admin provisions two departments and three accounts",
  Boolean(deptABody?.id) && Boolean(deptBBody?.id) && Boolean(employee) && Boolean(managerA) && Boolean(managerB),
  `departments=${deptA.response.status}/${deptB.response.status}`,
);

if (deptABody && deptBBody && employee && managerA && managerB) {
  const employeeSession = await login(employeeEmail, userPassword);
  const managerASession = await login(managerAEmail, userPassword);
  const managerBSession = await login(managerBEmail, userPassword);
  check(
    "all three accounts can sign in",
    Boolean(employeeSession) && Boolean(managerASession) && Boolean(managerBSession),
  );

  if (employeeSession && managerASession && managerBSession) {
    const employeeSubject = `SMK emp ${suffix}`;
    const managerASubject = `SMK mgra ${suffix}`;
    const managerBSubject = `SMK mgrb ${suffix}`;

    const employeeCreated = await api(employeeSession.cookie, "/api/transactions", {
      method: "POST",
      body: JSON.stringify({ subject: employeeSubject, body: "Employee request." }),
    });
    const managerACreated = await api(managerASession.cookie, "/api/transactions", {
      method: "POST",
      body: JSON.stringify({ subject: managerASubject, body: "Manager A request." }),
    });
    const managerBCreated = await api(managerBSession.cookie, "/api/transactions", {
      method: "POST",
      body: JSON.stringify({ subject: managerBSubject, body: "Manager B request." }),
    });
    const employeeTx = employeeCreated.response.status === 201 ? employeeCreated.body : null;
    const managerATx = managerACreated.response.status === 201 ? managerACreated.body : null;
    const managerBTx = managerBCreated.response.status === 201 ? managerBCreated.body : null;
    check(
      "each role creates a transaction in its own department",
      Boolean(employeeTx) &&
        Boolean(managerATx) &&
        Boolean(managerBTx) &&
        managerATx.departmentId === deptABody.id &&
        managerBTx.departmentId === deptBBody.id,
      `statuses=${employeeCreated.response.status}/${managerACreated.response.status}/${managerBCreated.response.status}`,
    );

    if (employeeTx && managerATx && managerBTx) {
      const employeeList = await api(employeeSession.cookie, "/api/transactions");
      const employeeRows = Array.isArray(employeeList.body) ? employeeList.body : [];
      check(
        "employee list contains only their own transactions",
        employeeList.response.ok &&
          employeeRows.length > 0 &&
          employeeRows.every((row) => row.createdByUserId === employeeSession.user.id) &&
          employeeRows.some((row) => row.subject === employeeSubject),
        `rows=${employeeRows.length}`,
      );

      const employeeReadsOther = await api(
        employeeSession.cookie,
        `/api/transactions/${managerATx.id}`,
      );
      check(
        "employee cannot read a department-mate's transaction",
        employeeReadsOther.response.status === 404,
        `status=${employeeReadsOther.response.status}`,
      );

      const employeeOwnPage = await page(
        employeeSession.cookie,
        `/transactions/${employeeTx.id}`,
      );
      check(
        "employee detail page renders no review actions",
        employeeOwnPage.response.ok &&
          !employeeOwnPage.html.includes('data-testid="approve-button"') &&
          !employeeOwnPage.html.includes('data-testid="reject-button"'),
        `status=${employeeOwnPage.response.status}`,
      );

      const employeeApprove = await api(
        employeeSession.cookie,
        `/api/transactions/${employeeTx.id}/approve`,
        { method: "POST" },
      );
      check(
        "employee cannot approve",
        employeeApprove.response.status === 403,
        `status=${employeeApprove.response.status}`,
      );

      const managerAList = await api(managerASession.cookie, "/api/transactions");
      const managerARows = Array.isArray(managerAList.body) ? managerAList.body : [];
      const managerASubjects = managerARows.map((row) => row.subject);
      check(
        "manager A sees department A and own transactions only",
        managerAList.response.ok &&
          managerASubjects.includes(employeeSubject) &&
          managerASubjects.includes(managerASubject) &&
          !managerASubjects.includes(managerBSubject),
        `subjects=${managerASubjects.join("|")}`,
      );

      const managerAEmployeePage = await page(
        managerASession.cookie,
        `/transactions/${employeeTx.id}`,
      );
      check(
        "manager A detail page offers review actions for the department transaction",
        managerAEmployeePage.response.ok &&
          managerAEmployeePage.html.includes('data-testid="approve-button"') &&
          managerAEmployeePage.html.includes('data-testid="reject-button"'),
        `status=${managerAEmployeePage.response.status}`,
      );

      const adminApprovesAtManagerStep = await api(
        admin.cookie,
        `/api/transactions/${employeeTx.id}/approve`,
        { method: "POST" },
      );
      check(
        "system admin cannot approve at the department manager step",
        adminApprovesAtManagerStep.response.status === 403,
        `status=${adminApprovesAtManagerStep.response.status}`,
      );

      const managerAApprove = await api(
        managerASession.cookie,
        `/api/transactions/${employeeTx.id}/approve`,
        { method: "POST" },
      );
      check(
        "manager A approval advances the transaction to system admin approval",
        managerAApprove.response.status === 200 &&
          managerAApprove.body?.status === "Submitted" &&
          managerAApprove.body?.currentStep === "SystemAdminApproval" &&
          managerAApprove.body?.assignedRole === "SystemAdmin" &&
          managerAApprove.body?.assignedDepartmentId === null &&
          managerAApprove.body?.reviewHistory?.length === 1 &&
          managerAApprove.body.reviewHistory[0].step === "DepartmentManagerReview" &&
          managerAApprove.body.reviewHistory[0].decision === "Approved" &&
          managerAApprove.body.reviewHistory[0].reviewerUserId === managerASession.user.id &&
          typeof managerAApprove.body.reviewHistory[0].reviewedAtUtc === "string" &&
          managerAApprove.body.reviewHistory[0].reviewedAtUtc.endsWith("Z"),
        `status=${managerAApprove.response.status}, body=${managerAApprove.body?.status ?? "-"}/${managerAApprove.body?.currentStep ?? "-"}`,
      );

      const intermediatePage = await page(
        managerASession.cookie,
        `/transactions/${employeeTx.id}`,
      );
      check(
        "manager A page after manager approval shows progress, history and no review actions",
        intermediatePage.response.ok &&
          /data-testid="transaction-status"[^>]*>Submitted</.test(intermediatePage.html) &&
          workflowStepState(intermediatePage.html, "DepartmentManagerReview") === "done" &&
          workflowStepState(intermediatePage.html, "SystemAdminApproval") === "current" &&
          reviewHistoryRows(intermediatePage.html).length === 1 &&
          intermediatePage.html.includes('data-step="DepartmentManagerReview"') &&
          intermediatePage.html.includes('data-decision="Approved"') &&
          !intermediatePage.html.includes('data-testid="approve-button"') &&
          !intermediatePage.html.includes('data-testid="reject-button"'),
        `status=${intermediatePage.response.status}`,
      );

      const managerAApprovesAtAdminStep = await api(
        managerASession.cookie,
        `/api/transactions/${employeeTx.id}/approve`,
        { method: "POST" },
      );
      check(
        "manager A cannot approve the system admin step",
        managerAApprovesAtAdminStep.response.status === 403,
        `status=${managerAApprovesAtAdminStep.response.status}`,
      );

      const adminIntermediatePage = await page(
        admin.cookie,
        `/transactions/${employeeTx.id}`,
      );
      check(
        "system admin detail page offers review actions at the admin step",
        adminIntermediatePage.response.ok &&
          workflowStepState(adminIntermediatePage.html, "DepartmentManagerReview") === "done" &&
          workflowStepState(adminIntermediatePage.html, "SystemAdminApproval") === "current" &&
          adminIntermediatePage.html.includes('data-testid="approve-button"') &&
          adminIntermediatePage.html.includes('data-testid="reject-button"') &&
          adminIntermediatePage.html.includes('data-role="SystemAdmin"'),
        `status=${adminIntermediatePage.response.status}`,
      );

      const adminApprove = await api(
        admin.cookie,
        `/api/transactions/${employeeTx.id}/approve`,
        { method: "POST" },
      );
      check(
        "system admin final approval completes the two-step chain",
        adminApprove.response.status === 200 &&
          adminApprove.body?.status === "Approved" &&
          adminApprove.body?.currentStep === null &&
          adminApprove.body?.assignedRole === null &&
          adminApprove.body?.assignedDepartmentId === null &&
          adminApprove.body?.reviewHistory?.length === 2 &&
          adminApprove.body.reviewHistory[0].step === "DepartmentManagerReview" &&
          adminApprove.body.reviewHistory[0].decision === "Approved" &&
          adminApprove.body.reviewHistory[0].reviewerUserId === managerASession.user.id &&
          adminApprove.body.reviewHistory[1].step === "SystemAdminApproval" &&
          adminApprove.body.reviewHistory[1].decision === "Approved" &&
          adminApprove.body.reviewHistory[1].reviewerUserId === admin.user.id,
        `status=${adminApprove.response.status}, body=${adminApprove.body?.status ?? "-"}`,
      );

      const approvedPage = await page(
        admin.cookie,
        `/transactions/${employeeTx.id}`,
      );
      check(
        "approved transaction renders both completed steps, history and no review actions",
        approvedPage.response.ok &&
          /data-testid="transaction-status"[^>]*>Approved</.test(approvedPage.html) &&
          workflowStepState(approvedPage.html, "DepartmentManagerReview") === "done" &&
          workflowStepState(approvedPage.html, "SystemAdminApproval") === "done" &&
          reviewHistoryRows(approvedPage.html).length === 2 &&
          approvedPage.html.includes('data-role="SystemAdmin"') === false &&
          !approvedPage.html.includes('data-testid="approve-button"'),
        `status=${approvedPage.response.status}`,
      );

      const managerAApprovesOther = await api(
        managerASession.cookie,
        `/api/transactions/${managerBTx.id}/approve`,
        { method: "POST" },
      );
      check(
        "manager A cannot approve another department's transaction",
        managerAApprovesOther.response.status === 404,
        `status=${managerAApprovesOther.response.status}`,
      );

      const managerBList = await api(managerBSession.cookie, "/api/transactions");
      const managerBRows = Array.isArray(managerBList.body) ? managerBList.body : [];
      const managerBSubjects = managerBRows.map((row) => row.subject);
      check(
        "manager B cannot see department A's transactions",
        managerBList.response.ok &&
          managerBSubjects.includes(managerBSubject) &&
          !managerBSubjects.includes(employeeSubject) &&
          !managerBSubjects.includes(managerASubject),
        `subjects=${managerBSubjects.join("|")}`,
      );

      const managerBReadsOther = await api(
        managerBSession.cookie,
        `/api/transactions/${employeeTx.id}`,
      );
      check(
        "manager B gets 404 for department A's transaction by id",
        managerBReadsOther.response.status === 404,
        `status=${managerBReadsOther.response.status}`,
      );

      const managerBPage = await page(
        managerBSession.cookie,
        `/transactions/${employeeTx.id}`,
      );
      check(
        "manager B detail page returns 404 for department A's transaction",
        managerBPage.response.status === 404,
        `status=${managerBPage.response.status}`,
      );
    }
  }
}

// Leave the smoke departments deactivated; verification removes smk% rows by SQL.
for (const department of [deptABody, deptBBody]) {
  if (department?.id) {
    await api(admin.cookie, `/api/departments/${department.id}/deactivate`, { method: "POST" });
  }
}

const failed = results.filter((result) => !result.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
