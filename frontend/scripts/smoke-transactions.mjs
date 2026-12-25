// Transactions smoke test through the Next.js app.
// Requires: API + Next running, and SMOKE_EMAIL / SMOKE_PASSWORD for the write checks.
const app = process.env.APP_URL ?? "http://localhost:3000";
const email = process.env.SMOKE_EMAIL;
const password = process.env.SMOKE_PASSWORD;

const results = [];
function check(name, ok, detail) {
  results.push({ name, ok });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? `  (${detail})` : ""}`);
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

function workflowStepDecision(html, step) {
  return workflowStepTag(html, step).match(/\bdata-decision="([^"]*)"/)?.[1] ?? null;
}

function reviewHistoryRows(html) {
  return [...html.matchAll(/<li\b[^>]*data-testid="review-history-row"[^>]*>/g)].map(
    (match) => match[0],
  );
}

function reviewHistoryComments(html) {
  return [
    ...html.matchAll(
      /<p\b[^>]*data-testid="review-history-comment"[^>]*>[\s\S]*?<\/p>/g,
    ),
  ].map((match) => match[0]);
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

async function createUser(adminCookie, userEmail, fullName, role, departmentId) {
  const response = await fetch(`${app}/api/users`, {
    method: "POST",
    headers: { "content-type": "application/json", cookie: adminCookie },
    body: JSON.stringify({
      email: userEmail,
      fullName,
      password: "Passw0rd!",
      role,
      departmentId,
    }),
  });
  return response.status === 201 ? response.json() : null;
}

const anonList = await fetch(`${app}/transactions`, { redirect: "manual" });
check(
  "anonymous /transactions redirects to /login",
  [302, 303, 307, 308].includes(anonList.status) &&
    (anonList.headers.get("location") ?? "").endsWith("/login"),
  `status=${anonList.status}`,
);

const anon = await fetch(`${app}/transactions/new`, { redirect: "manual" });
check(
  "anonymous /transactions/new redirects to /login",
  [302, 303, 307, 308].includes(anon.status) &&
    (anon.headers.get("location") ?? "").endsWith("/login"),
  `status=${anon.status}`,
);

const anonymousList = await fetch(`${app}/api/transactions`);
check(
  "anonymous API list is rejected with 401",
  anonymousList.status === 401,
  `status=${anonymousList.status}`,
);

const anonymousCreate = await fetch(`${app}/api/transactions`, {
  method: "POST",
  headers: { "content-type": "application/json" },
  body: JSON.stringify({ subject: "Anonymous", body: "Anonymous" }),
});
check(
  "anonymous create is rejected with 401",
  anonymousCreate.status === 401,
  `status=${anonymousCreate.status}`,
);

const anonymousApprove = await fetch(
  `${app}/api/transactions/${crypto.randomUUID()}/approve`,
  { method: "POST" },
);
check(
  "anonymous approve is rejected with 401",
  anonymousApprove.status === 401,
  `status=${anonymousApprove.status}`,
);

if (!email || !password) {
  console.log("\nSMOKE_EMAIL / SMOKE_PASSWORD not set: write checks skipped");
  process.exit(results.every((r) => r.ok) ? 0 : 1);
}

const login = await fetch(`${app}/api/auth/login`, {
  method: "POST",
  headers: { "content-type": "application/json" },
  body: JSON.stringify({ email, password }),
});
const authCookie = (login.headers.getSetCookie?.() ?? []).find((c) =>
  c.startsWith("adminflow.auth="),
);
if (!login.ok || !authCookie) {
  check("login succeeds", false, `status=${login.status}`);
  process.exit(1);
}
const cookie = authCookie.split(";")[0];

const page = await fetch(`${app}/transactions/new`, {
  headers: { cookie },
  redirect: "manual",
});
const html = page.ok ? await page.text() : "";
check(
  "signed-in /transactions/new renders the form",
  page.ok && html.includes("New transaction"),
  `status=${page.status}`,
);

const meResponse = await fetch(`${app}/api/auth/me`, { headers: { cookie } });
const me = meResponse.ok ? await meResponse.json() : null;
check("current user resolves for the stamping check", Boolean(me?.id), `status=${meResponse.status}`);

const subject = `SMK transaction ${Math.floor(Math.random() * 90000) + 10000}`;
const created = await fetch(`${app}/api/transactions`, {
  method: "POST",
  headers: { "content-type": "application/json", cookie },
  body: JSON.stringify({
    subject,
    body: "Smoke test body.",
    // must be ignored: the server stamps these from the session
    createdByUserId: crypto.randomUUID(),
    departmentId: crypto.randomUUID(),
  }),
});
const createdBody = created.status === 201 ? await created.json() : null;
check(
  "create transaction returns 201 with Submitted status",
  created.status === 201 && createdBody?.status === "Submitted",
  `status=${created.status}`,
);
check(
  "created transaction echoes the subject",
  createdBody?.subject === subject,
  `subject=${createdBody?.subject ?? "-"}`,
);
check(
  "creator is stamped from the session, not the request body",
  Boolean(createdBody?.createdByUserId) && createdBody?.createdByUserId === me?.id,
  `createdBy=${createdBody?.createdByUserId ?? "-"}`,
);
check(
  "department is stamped from the session, not the request body",
  createdBody?.departmentId === me?.departmentId,
  `department=${createdBody?.departmentId ?? "null"}`,
);
check(
  "Location header points at the new transaction",
  created.headers.get("location") === `/api/transactions/${createdBody?.id}`,
  `location=${created.headers.get("location") ?? "-"}`,
);
check(
  "created transaction starts at system admin approval with assignment fields",
  createdBody?.status === "Submitted" &&
    createdBody?.currentStep === "SystemAdminApproval" &&
    createdBody?.assignedRole === "SystemAdmin" &&
    createdBody?.assignedDepartmentId === null &&
    Array.isArray(createdBody?.reviewHistory) &&
    createdBody.reviewHistory.length === 0,
  `step=${createdBody?.currentStep ?? "-"}, role=${createdBody?.assignedRole ?? "-"}`,
);

if (createdBody) {
  const apiList = await fetch(`${app}/api/transactions`, { headers: { cookie } });
  const apiListBody = apiList.ok ? await apiList.json() : [];
  check(
    "API list contains the new transaction",
    apiList.status === 200 &&
      Array.isArray(apiListBody) &&
      apiListBody.some((item) => item.id === createdBody.id),
    `status=${apiList.status}, rows=${Array.isArray(apiListBody) ? apiListBody.length : "-"}`,
  );

  const listed = Array.isArray(apiListBody)
    ? apiListBody.find((item) => item.id === createdBody.id)
    : null;
  check(
    "list timestamps are serialized as UTC",
    typeof listed?.createdAtUtc === "string" && listed.createdAtUtc.endsWith("Z"),
    `createdAtUtc=${listed?.createdAtUtc ?? "-"}`,
  );
  check(
    "list rows omit the transaction body",
    Boolean(listed) && !("body" in listed),
    listed ? `keys=${Object.keys(listed).join("|")}` : "-",
  );
  check(
    "list rows include workflow assignment fields without comments or review history",
    listed?.currentStep === "SystemAdminApproval" &&
      listed?.assignedRole === "SystemAdmin" &&
      listed?.assignedDepartmentId === null &&
      !("comment" in listed) &&
      !("reviewHistory" in listed),
    listed ? `keys=${Object.keys(listed).join("|")}` : "-",
  );

  const apiDetail = await fetch(`${app}/api/transactions/${createdBody.id}`, {
    headers: { cookie },
  });
  const apiDetailBody = apiDetail.ok ? await apiDetail.json() : null;
  check(
    "API detail returns the transaction",
    apiDetail.status === 200 && apiDetailBody?.subject === subject,
    `status=${apiDetail.status}`,
  );
  check(
    "detail timestamps are serialized as UTC",
    typeof apiDetailBody?.createdAtUtc === "string" &&
      apiDetailBody.createdAtUtc.endsWith("Z"),
    `createdAtUtc=${apiDetailBody?.createdAtUtc ?? "-"}`,
  );
  check(
    "API detail includes workflow fields and empty review history",
    apiDetailBody?.currentStep === "SystemAdminApproval" &&
      apiDetailBody?.assignedRole === "SystemAdmin" &&
      apiDetailBody?.assignedDepartmentId === null &&
      Array.isArray(apiDetailBody?.reviewHistory) &&
      apiDetailBody.reviewHistory.length === 0,
    `step=${apiDetailBody?.currentStep ?? "-"}`,
  );

  const listPage = await fetch(`${app}/transactions`, {
    headers: { cookie },
    redirect: "manual",
  });
  const listHtml = listPage.ok ? await listPage.text() : "";
  check(
    "signed-in /transactions lists the transaction",
    listPage.ok &&
      listHtml.includes('data-testid="transaction-subject"') &&
      listHtml.includes(subject),
    `status=${listPage.status}`,
  );

  const detailPage = await fetch(`${app}/transactions/${createdBody.id}`, {
    headers: { cookie },
    redirect: "manual",
  });
  const detailHtml = detailPage.ok ? await detailPage.text() : "";
  check(
    "detail page shows the transaction",
    detailPage.ok &&
      detailHtml.includes('data-testid="transaction-subject"') &&
      detailHtml.includes(subject),
    `status=${detailPage.status}`,
  );
  check(
    "detail page offers review actions to an approver",
    detailPage.ok &&
      detailHtml.includes('data-testid="approve-button"') &&
      detailHtml.includes('data-testid="reject-button"'),
    `status=${detailPage.status}`,
  );
  check(
    "detail page renders workflow progress, assignment and empty review history",
    detailPage.ok &&
      detailHtml.includes('data-testid="workflow-progress"') &&
      workflowStepState(detailHtml, "SystemAdminApproval") === "current" &&
      detailHtml.includes('data-testid="transaction-assignment"') &&
      detailHtml.includes('data-role="SystemAdmin"') &&
      detailHtml.includes('data-testid="review-history-empty"') &&
      !detailHtml.includes('data-step="DepartmentManagerReview"'),
    `status=${detailPage.status}`,
  );

  const approve = await fetch(`${app}/api/transactions/${createdBody.id}/approve`, {
    method: "POST",
    headers: { cookie },
  });
  const approvedBody = approve.ok ? await approve.json() : null;
  check(
    "approve returns the approved transaction with final review history",
    approve.status === 200 &&
      approvedBody?.status === "Approved" &&
      approvedBody?.currentStep === null &&
      approvedBody?.assignedRole === null &&
      approvedBody?.assignedDepartmentId === null &&
      approvedBody?.reviewHistory?.length === 1 &&
      approvedBody.reviewHistory[0].step === "SystemAdminApproval" &&
      approvedBody.reviewHistory[0].decision === "Approved" &&
      approvedBody.reviewHistory[0].comment === null &&
      approvedBody.reviewHistory[0].reviewerUserId === me?.id &&
      typeof approvedBody.reviewHistory[0].reviewedAtUtc === "string" &&
      approvedBody.reviewHistory[0].reviewedAtUtc.endsWith("Z"),
    `status=${approve.status}, body=${approvedBody?.status ?? "-"}`,
  );

  const approvedPage = await fetch(`${app}/transactions/${createdBody.id}`, {
    headers: { cookie },
    redirect: "manual",
  });
  const approvedHtml = approvedPage.ok ? await approvedPage.text() : "";
  check(
    "detail page shows the approved status",
    approvedPage.ok &&
      /data-testid="transaction-status"[^>]*>Approved</.test(approvedHtml),
    `status=${approvedPage.status}`,
  );
  check(
    "review actions disappear after approval",
    approvedPage.ok && !approvedHtml.includes('data-testid="approve-button"'),
    `status=${approvedPage.status}`,
  );
  check(
    "approved detail page renders completed workflow step and UTC review history",
    approvedPage.ok &&
      workflowStepState(approvedHtml, "SystemAdminApproval") === "done" &&
      workflowStepDecision(approvedHtml, "SystemAdminApproval") === "Approved" &&
      reviewHistoryRows(approvedHtml).length === 1 &&
      approvedHtml.includes('data-testid="review-history-row"') &&
      approvedHtml.includes('data-step="SystemAdminApproval"') &&
      approvedHtml.includes('data-decision="Approved"') &&
      /\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC/.test(approvedHtml),
    `status=${approvedPage.status}`,
  );

  const reapprove = await fetch(`${app}/api/transactions/${createdBody.id}/approve`, {
    method: "POST",
    headers: { cookie },
  });
  check(
    "approving an already approved transaction is a conflict",
    reapprove.status === 409,
    `status=${reapprove.status}`,
  );

  const rejectSubject = `SMK reject ${Math.floor(Math.random() * 90000) + 10000}`;
  const rejectCreated = await fetch(`${app}/api/transactions`, {
    method: "POST",
    headers: { "content-type": "application/json", cookie },
    body: JSON.stringify({ subject: rejectSubject, body: "Smoke rejection." }),
  });
  const rejectCreatedBody = rejectCreated.ok ? await rejectCreated.json() : null;
  check(
    "second transaction is ready for rejection",
    rejectCreated.status === 201 && Boolean(rejectCreatedBody?.id),
    `status=${rejectCreated.status}`,
  );

  if (rejectCreatedBody) {
    const reject = await fetch(`${app}/api/transactions/${rejectCreatedBody.id}/reject`, {
      method: "POST",
      headers: { cookie },
    });
    const rejectedBody = reject.ok ? await reject.json() : null;
    check(
      "reject returns the rejected transaction with final rejection review",
      reject.status === 200 &&
        rejectedBody?.status === "Rejected" &&
        rejectedBody?.currentStep === null &&
        rejectedBody?.assignedRole === null &&
        rejectedBody?.assignedDepartmentId === null &&
        rejectedBody?.reviewHistory?.length === 1 &&
        rejectedBody.reviewHistory[0].step === "SystemAdminApproval" &&
        rejectedBody.reviewHistory[0].decision === "Rejected" &&
        rejectedBody.reviewHistory[0].comment === null &&
        rejectedBody.reviewHistory[0].reviewerUserId === me?.id &&
        rejectedBody.reviewHistory[0].reviewedAtUtc.endsWith("Z"),
      `status=${reject.status}, body=${rejectedBody?.status ?? "-"}`,
    );

    const rejectedPage = await fetch(`${app}/transactions/${rejectCreatedBody.id}`, {
      headers: { cookie },
      redirect: "manual",
    });
    const rejectedHtml = rejectedPage.ok ? await rejectedPage.text() : "";
    check(
      "detail page shows the rejected status",
      rejectedPage.ok &&
        /data-testid="transaction-status"[^>]*>Rejected</.test(rejectedHtml),
      `status=${rejectedPage.status}`,
    );
    check(
      "rejected detail page renders the rejected history step without actions",
      rejectedPage.ok &&
        workflowStepState(rejectedHtml, "SystemAdminApproval") === "done" &&
        workflowStepDecision(rejectedHtml, "SystemAdminApproval") === "Rejected" &&
        reviewHistoryRows(rejectedHtml).length === 1 &&
        rejectedHtml.includes('data-decision="Rejected"') &&
        !rejectedHtml.includes('data-testid="approve-button"') &&
        !rejectedHtml.includes('data-testid="reject-button"'),
      `status=${rejectedPage.status}`,
    );
  }

  const raceSubject = `SMK race ${Math.floor(Math.random() * 90000) + 10000}`;
  const raceCreated = await fetch(`${app}/api/transactions`, {
    method: "POST",
    headers: { "content-type": "application/json", cookie },
    body: JSON.stringify({ subject: raceSubject, body: "Smoke concurrency." }),
  });
  const raceCreatedBody = raceCreated.ok ? await raceCreated.json() : null;
  check(
    "third transaction is ready for the concurrency check",
    raceCreated.status === 201 && Boolean(raceCreatedBody?.id),
    `status=${raceCreated.status}`,
  );

  if (raceCreatedBody) {
    const review = () =>
      fetch(`${app}/api/transactions/${raceCreatedBody.id}/approve`, {
        method: "POST",
        headers: { cookie },
      });
    const [firstReview, secondReview] = await Promise.all([review(), review()]);
    const raceStatuses = [firstReview.status, secondReview.status].sort();
    check(
      "concurrent approvals produce exactly one winner",
      raceStatuses[0] === 200 && raceStatuses[1] === 409,
      `statuses=${raceStatuses.join(",")}`,
    );
  }

  const missingApprove = await fetch(
    `${app}/api/transactions/${crypto.randomUUID()}/approve`,
    { method: "POST", headers: { cookie } },
  );
  check(
    "unknown transaction cannot be approved",
    missingApprove.status === 404,
    `status=${missingApprove.status}`,
  );

  const missingPage = await fetch(`${app}/transactions/${crypto.randomUUID()}`, {
    headers: { cookie },
    redirect: "manual",
  });
  check("unknown transaction id shows the 404 page", missingPage.status === 404, `status=${missingPage.status}`);
}

// Fixed manager → system admin chain, rejection at either step, and
// assigned-step-only review actions through the real Next.js pages.
const chainSuffix = Math.floor(Math.random() * 90000) + 10000;
const chainDeptResponse = await fetch(`${app}/api/departments`, {
  method: "POST",
  headers: { "content-type": "application/json", cookie },
  body: JSON.stringify({
    name: `SMK Chain Dept ${chainSuffix}`,
    code: `SMKCH${chainSuffix}`,
  }),
});
const chainDept = chainDeptResponse.status === 201 ? await chainDeptResponse.json() : null;
const chainEmployeeEmail = `smk-chain-emp-${chainSuffix}@example.com`;
const chainManagerEmail = `smk-chain-mgr-${chainSuffix}@example.com`;
const chainEmployee = chainDept?.id
  ? await createUser(
      cookie,
      chainEmployeeEmail,
      "Smoke Chain Employee",
      "Employee",
      chainDept.id,
    )
  : null;
const chainManager = chainDept?.id
  ? await createUser(
      cookie,
      chainManagerEmail,
      "Smoke Chain Manager",
      "DepartmentManager",
      chainDept.id,
    )
  : null;
const chainEmployeeSession = chainEmployee
  ? await signIn(chainEmployeeEmail, "Passw0rd!")
  : null;
const chainManagerSession = chainManager
  ? await signIn(chainManagerEmail, "Passw0rd!")
  : null;
check(
  "fixed-chain department and accounts are provisioned and signed in",
  Boolean(
    chainDept?.id &&
      chainEmployee &&
      chainManager &&
      chainEmployeeSession &&
      chainManagerSession,
  ),
  `department=${chainDeptResponse.status}`,
);

if (
  chainDept?.id &&
  chainEmployee &&
  chainManager &&
  chainEmployeeSession &&
  chainManagerSession
) {
  async function detailPage(sessionCookie, id) {
    const response = await fetch(`${app}/transactions/${id}`, {
      headers: { cookie: sessionCookie },
      redirect: "manual",
    });
    return { response, html: response.ok ? await response.text() : "" };
  }

  async function createChainTransaction(sessionCookie, subject) {
    const response = await fetch(`${app}/api/transactions`, {
      method: "POST",
      headers: { "content-type": "application/json", cookie: sessionCookie },
      body: JSON.stringify({ subject, body: "Fixed workflow smoke body." }),
    });
    return { response, body: response.status === 201 ? await response.json() : null };
  }

  async function reviewWith(sessionCookie, id, action, comment) {
    const init = {
      method: "POST",
      headers: { cookie: sessionCookie },
    };
    if (comment !== undefined) {
      init.headers["content-type"] = "application/json";
      init.body = JSON.stringify({ comment });
    }
    const response = await fetch(`${app}/api/transactions/${id}/${action}`, init);
    const body = await response.json().catch(() => null);
    return { response, body };
  }

  const chainSubject = `SMK chain ${chainSuffix}`;
  const chainCreated = await createChainTransaction(
    chainEmployeeSession.cookie,
    chainSubject,
  );
  const chainTx = chainCreated.body;
  check(
    "employee transaction starts at department manager review with assignment",
    chainCreated.response.status === 201 &&
      chainTx?.status === "Submitted" &&
      chainTx?.departmentId === chainDept.id &&
      chainTx?.currentStep === "DepartmentManagerReview" &&
      chainTx?.assignedRole === "DepartmentManager" &&
      chainTx?.assignedDepartmentId === chainDept.id &&
      Array.isArray(chainTx?.reviewHistory) &&
      chainTx.reviewHistory.length === 0,
    `status=${chainCreated.response.status}, step=${chainTx?.currentStep ?? "-"}`,
  );

  if (chainTx?.id) {
    const managerAtManager = await detailPage(chainManagerSession.cookie, chainTx.id);
    check(
      "manager detail page shows actions, assignment, current and upcoming steps",
      managerAtManager.response.ok &&
        managerAtManager.html.includes('data-testid="approve-button"') &&
        managerAtManager.html.includes('data-testid="reject-button"') &&
        workflowStepState(managerAtManager.html, "DepartmentManagerReview") ===
          "current" &&
        workflowStepState(managerAtManager.html, "SystemAdminApproval") ===
          "upcoming" &&
        managerAtManager.html.includes('data-role="DepartmentManager"') &&
        managerAtManager.html.includes(`data-department-id="${chainDept.id}"`) &&
        managerAtManager.html.includes('data-testid="review-history-empty"'),
      `status=${managerAtManager.response.status}`,
    );
    check(
      "manager detail page renders an optional comment field capped at 1000 characters",
      managerAtManager.response.ok &&
        managerAtManager.html.includes('data-testid="review-comment"') &&
        /<textarea\b[^>]*data-testid="review-comment"[^>]*maxlength="1000"/i.test(
          managerAtManager.html,
        ) &&
        managerAtManager.html.includes('for="review-comment"') &&
        !managerAtManager.html.includes('data-testid="review-history-comment"'),
      `status=${managerAtManager.response.status}`,
    );

    const adminAtManager = await detailPage(cookie, chainTx.id);
    check(
      "system admin detail page hides review actions at manager step",
      adminAtManager.response.ok &&
        !adminAtManager.html.includes('data-testid="approve-button"') &&
        !adminAtManager.html.includes('data-testid="reject-button"') &&
        workflowStepState(adminAtManager.html, "DepartmentManagerReview") ===
          "current" &&
        workflowStepState(adminAtManager.html, "SystemAdminApproval") ===
          "upcoming",
      `status=${adminAtManager.response.status}`,
    );

    const adminEarly = await reviewWith(cookie, chainTx.id, "approve");
    check(
      "system admin cannot approve at the manager step",
      adminEarly.response.status === 403,
      `status=${adminEarly.response.status}`,
    );

    const managerComment =
      `  Looks good <b>from manager</b>\nProceed with admin review (${chainSuffix}).  `;
    const managerTrimmedComment =
      `Looks good <b>from manager</b>\nProceed with admin review (${chainSuffix}).`;
    const managerCommentHtml =
      `Looks good &lt;b&gt;from manager&lt;/b&gt;\nProceed with admin review (${chainSuffix}).`;
    const managerApprove = await reviewWith(
      chainManagerSession.cookie,
      chainTx.id,
      "approve",
      managerComment,
    );
    const managerApproved = managerApprove.body;
    check(
      "manager approval with comment advances to system admin approval and stays submitted",
      managerApprove.response.status === 200 &&
        managerApproved?.status === "Submitted" &&
        managerApproved?.currentStep === "SystemAdminApproval" &&
        managerApproved?.assignedRole === "SystemAdmin" &&
        managerApproved?.assignedDepartmentId === null &&
        managerApproved?.reviewHistory?.length === 1 &&
        managerApproved.reviewHistory[0].step === "DepartmentManagerReview" &&
        managerApproved.reviewHistory[0].decision === "Approved" &&
        managerApproved.reviewHistory[0].comment === managerTrimmedComment &&
        managerApproved.reviewHistory[0].reviewerUserId === chainManagerSession.user.id &&
        managerApproved.reviewHistory[0].reviewedAtUtc.endsWith("Z"),
      `status=${managerApprove.response.status}, step=${managerApproved?.currentStep ?? "-"}`,
    );

    const managerAfter = await detailPage(chainManagerSession.cookie, chainTx.id);
    check(
      "manager page after approval hides actions and shows the admin step current",
      managerAfter.response.ok &&
        /data-testid="transaction-status"[^>]*>Submitted</.test(managerAfter.html) &&
        workflowStepState(managerAfter.html, "DepartmentManagerReview") === "done" &&
        workflowStepDecision(managerAfter.html, "DepartmentManagerReview") ===
          "Approved" &&
        workflowStepState(managerAfter.html, "SystemAdminApproval") === "current" &&
        reviewHistoryRows(managerAfter.html).length === 1 &&
        reviewHistoryComments(managerAfter.html).length === 1 &&
        reviewHistoryComments(managerAfter.html).some(
          (comment) =>
            comment.includes("whitespace-pre-wrap") &&
            comment.includes(managerCommentHtml) &&
            !comment.includes("<b>from manager</b>"),
        ) &&
        !managerAfter.html.includes('data-testid="approve-button"') &&
        !managerAfter.html.includes('data-testid="reject-button"'),
      `status=${managerAfter.response.status}`,
    );

    const adminAtAdmin = await detailPage(cookie, chainTx.id);
    check(
      "system admin detail page offers review actions at the admin step",
      adminAtAdmin.response.ok &&
        adminAtAdmin.html.includes('data-testid="approve-button"') &&
        adminAtAdmin.html.includes('data-testid="reject-button"') &&
        workflowStepState(adminAtAdmin.html, "DepartmentManagerReview") === "done" &&
        workflowStepState(adminAtAdmin.html, "SystemAdminApproval") === "current" &&
        reviewHistoryRows(adminAtAdmin.html).length === 1 &&
        adminAtAdmin.html.includes('data-role="SystemAdmin"'),
      `status=${adminAtAdmin.response.status}`,
    );

    const adminFinal = await reviewWith(cookie, chainTx.id, "approve");
    const adminFinalBody = adminFinal.body;
    check(
      "system admin final approval without a comment completes the ordered chain",
      adminFinal.response.status === 200 &&
        adminFinalBody?.status === "Approved" &&
        adminFinalBody?.currentStep === null &&
        adminFinalBody?.assignedRole === null &&
        adminFinalBody?.assignedDepartmentId === null &&
        adminFinalBody?.reviewHistory?.length === 2 &&
        adminFinalBody.reviewHistory[0].step === "DepartmentManagerReview" &&
        adminFinalBody.reviewHistory[0].decision === "Approved" &&
        adminFinalBody.reviewHistory[0].comment === managerTrimmedComment &&
        adminFinalBody.reviewHistory[0].reviewerUserId === chainManagerSession.user.id &&
        adminFinalBody.reviewHistory[1].step === "SystemAdminApproval" &&
        adminFinalBody.reviewHistory[1].decision === "Approved" &&
        adminFinalBody.reviewHistory[1].comment === null &&
        adminFinalBody.reviewHistory[1].reviewerUserId === me?.id &&
        adminFinalBody.reviewHistory.every((review) => review.reviewedAtUtc.endsWith("Z")),
      `status=${adminFinal.response.status}, body=${adminFinalBody?.status ?? "-"}`,
    );

    const finalPage = await detailPage(cookie, chainTx.id);
    check(
      "final detail page renders both completed steps and two UTC history rows",
      finalPage.response.ok &&
        /data-testid="transaction-status"[^>]*>Approved</.test(finalPage.html) &&
        workflowStepState(finalPage.html, "DepartmentManagerReview") === "done" &&
        workflowStepDecision(finalPage.html, "DepartmentManagerReview") === "Approved" &&
        workflowStepState(finalPage.html, "SystemAdminApproval") === "done" &&
        workflowStepDecision(finalPage.html, "SystemAdminApproval") === "Approved" &&
        reviewHistoryRows(finalPage.html).length === 2 &&
        reviewHistoryComments(finalPage.html).length === 1 &&
        reviewHistoryComments(finalPage.html)[0].includes(managerCommentHtml) &&
        finalPage.html.includes("You") &&
        /\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC/.test(finalPage.html) &&
        !finalPage.html.includes('data-testid="approve-button"') &&
        !finalPage.html.includes('data-testid="reject-button"') &&
        !finalPage.html.includes('data-role="SystemAdmin"') &&
        !finalPage.html.includes('data-role="DepartmentManager"'),
      `status=${finalPage.response.status}`,
    );

    const creatorPage = await detailPage(chainEmployeeSession.cookie, chainTx.id);
    check(
      "creator detail page shows progress and history without review actions",
      creatorPage.response.ok &&
        workflowStepState(creatorPage.html, "DepartmentManagerReview") === "done" &&
        workflowStepState(creatorPage.html, "SystemAdminApproval") === "done" &&
        reviewHistoryRows(creatorPage.html).length === 2 &&
        reviewHistoryComments(creatorPage.html).length === 1 &&
        creatorPage.html.includes(managerCommentHtml) &&
        !creatorPage.html.includes('data-testid="approve-button"') &&
        !creatorPage.html.includes('data-testid="reject-button"'),
      `status=${creatorPage.response.status}`,
    );

    const overflowCreated = await createChainTransaction(
      chainEmployeeSession.cookie,
      `SMK chain overflow ${chainSuffix}`,
    );
    const overflowTx = overflowCreated.body;
    if (overflowTx?.id) {
      const overflowApproval = await reviewWith(
        chainManagerSession.cookie,
        overflowTx.id,
        "approve",
        "x".repeat(1001),
      );
      check(
        "approve with an overlong comment returns 400",
        overflowApproval.response.status === 400 &&
          (overflowApproval.body?.message ?? "").includes("1000"),
        `status=${overflowApproval.response.status}`,
      );

      const overflowDetailResponse = await fetch(
        `${app}/api/transactions/${overflowTx.id}`,
        { headers: { cookie: chainManagerSession.cookie } },
      );
      const overflowDetail = overflowDetailResponse.ok
        ? await overflowDetailResponse.json()
        : null;
      check(
        "overlong comment is rejected without saving a review",
        overflowDetailResponse.status === 200 &&
          overflowDetail?.status === "Submitted" &&
          overflowDetail?.currentStep === "DepartmentManagerReview" &&
          overflowDetail?.reviewHistory?.length === 0,
        `status=${overflowDetailResponse.status}`,
      );
    } else {
      check(
        "overflow transaction is ready for comment validation",
        false,
        `status=${overflowCreated.response.status}`,
      );
    }
  }

  const rejectManagerCreated = await createChainTransaction(
    chainEmployeeSession.cookie,
    `SMK chain reject manager ${chainSuffix}`,
  );
  const rejectManagerTx = rejectManagerCreated.body;
  check(
    "second employee transaction starts at manager review for rejection",
    rejectManagerCreated.response.status === 201 &&
      rejectManagerTx?.currentStep === "DepartmentManagerReview",
    `status=${rejectManagerCreated.response.status}`,
  );

  if (rejectManagerTx?.id) {
    const beforeReject = await detailPage(
      chainManagerSession.cookie,
      rejectManagerTx.id,
    );
    check(
      "manager has review actions before rejecting at manager step",
      beforeReject.response.ok &&
        beforeReject.html.includes('data-testid="approve-button"') &&
        beforeReject.html.includes('data-testid="reject-button"'),
      `status=${beforeReject.response.status}`,
    );

    const managerRejectComment = `  Missing receipt (${chainSuffix}).  `;
    const managerRejectTrimmedComment = `Missing receipt (${chainSuffix}).`;
    const managerReject = await reviewWith(
      chainManagerSession.cookie,
      rejectManagerTx.id,
      "reject",
      managerRejectComment,
    );
    check(
      "manager rejection with comment ends the workflow at the manager step",
      managerReject.response.status === 200 &&
        managerReject.body?.status === "Rejected" &&
        managerReject.body?.currentStep === null &&
        managerReject.body?.assignedRole === null &&
        managerReject.body?.assignedDepartmentId === null &&
        managerReject.body?.reviewHistory?.length === 1 &&
        managerReject.body.reviewHistory[0].step === "DepartmentManagerReview" &&
        managerReject.body.reviewHistory[0].decision === "Rejected" &&
        managerReject.body.reviewHistory[0].comment === managerRejectTrimmedComment &&
        managerReject.body.reviewHistory[0].reviewerUserId ===
          chainManagerSession.user.id,
      `status=${managerReject.response.status}, body=${managerReject.body?.status ?? "-"}`,
    );

    const rejectedAtManagerPage = await detailPage(
      chainManagerSession.cookie,
      rejectManagerTx.id,
    );
    check(
      "manager rejection page shows the rejected manager step and skipped admin step",
      rejectedAtManagerPage.response.ok &&
        /data-testid="transaction-status"[^>]*>Rejected</.test(
          rejectedAtManagerPage.html,
        ) &&
        workflowStepState(rejectedAtManagerPage.html, "DepartmentManagerReview") ===
          "done" &&
        workflowStepDecision(
          rejectedAtManagerPage.html,
          "DepartmentManagerReview",
        ) === "Rejected" &&
        workflowStepState(rejectedAtManagerPage.html, "SystemAdminApproval") ===
          "skipped" &&
        reviewHistoryRows(rejectedAtManagerPage.html).length === 1 &&
        reviewHistoryComments(rejectedAtManagerPage.html).length === 1 &&
        rejectedAtManagerPage.html.includes(managerRejectTrimmedComment) &&
        !rejectedAtManagerPage.html.includes('data-testid="approve-button"') &&
        !rejectedAtManagerPage.html.includes('data-testid="reject-button"'),
      `status=${rejectedAtManagerPage.response.status}`,
    );

    const rejectedAtManagerAdminPage = await detailPage(cookie, rejectManagerTx.id);
    check(
      "system admin sees completed history without actions for a manager rejection",
      rejectedAtManagerAdminPage.response.ok &&
        /data-testid="transaction-status"[^>]*>Rejected</.test(
          rejectedAtManagerAdminPage.html,
        ) &&
        workflowStepState(
          rejectedAtManagerAdminPage.html,
          "DepartmentManagerReview",
        ) === "done" &&
        workflowStepState(rejectedAtManagerAdminPage.html, "SystemAdminApproval") ===
          "skipped" &&
        reviewHistoryRows(rejectedAtManagerAdminPage.html).length === 1 &&
        reviewHistoryComments(rejectedAtManagerAdminPage.html).length === 1 &&
        rejectedAtManagerAdminPage.html.includes(managerRejectTrimmedComment) &&
        !rejectedAtManagerAdminPage.html.includes('data-testid="approve-button"') &&
        !rejectedAtManagerAdminPage.html.includes('data-testid="reject-button"'),
      `status=${rejectedAtManagerAdminPage.response.status}`,
    );
  }

  const rejectAdminCreated = await createChainTransaction(
    chainEmployeeSession.cookie,
    `SMK chain reject admin ${chainSuffix}`,
  );
  const rejectAdminTx = rejectAdminCreated.body;
  check(
    "third employee transaction starts at manager review for admin rejection",
    rejectAdminCreated.response.status === 201 &&
      rejectAdminTx?.currentStep === "DepartmentManagerReview",
    `status=${rejectAdminCreated.response.status}`,
  );

  if (rejectAdminTx?.id) {
    const managerPrep = await reviewWith(
      chainManagerSession.cookie,
      rejectAdminTx.id,
      "approve",
    );
    check(
      "manager approval prepares the admin-step rejection case",
      managerPrep.response.status === 200 &&
        managerPrep.body?.status === "Submitted" &&
        managerPrep.body?.currentStep === "SystemAdminApproval" &&
        managerPrep.body?.reviewHistory?.length === 1,
      `status=${managerPrep.response.status}, step=${managerPrep.body?.currentStep ?? "-"}`,
    );

    const adminBeforeReject = await detailPage(cookie, rejectAdminTx.id);
    check(
      "system admin has review actions before rejecting at the admin step",
      adminBeforeReject.response.ok &&
        adminBeforeReject.html.includes('data-testid="approve-button"') &&
        adminBeforeReject.html.includes('data-testid="reject-button"') &&
        workflowStepState(adminBeforeReject.html, "SystemAdminApproval") ===
          "current",
      `status=${adminBeforeReject.response.status}`,
    );

    const adminReject = await reviewWith(cookie, rejectAdminTx.id, "reject");
    check(
      "system admin rejection records manager approval then admin rejection",
      adminReject.response.status === 200 &&
        adminReject.body?.status === "Rejected" &&
        adminReject.body?.currentStep === null &&
        adminReject.body?.assignedRole === null &&
        adminReject.body?.assignedDepartmentId === null &&
        adminReject.body?.reviewHistory?.length === 2 &&
        adminReject.body.reviewHistory[0].step === "DepartmentManagerReview" &&
        adminReject.body.reviewHistory[0].decision === "Approved" &&
        adminReject.body.reviewHistory[0].comment === null &&
        adminReject.body.reviewHistory[0].reviewerUserId ===
          chainManagerSession.user.id &&
        adminReject.body.reviewHistory[1].step === "SystemAdminApproval" &&
        adminReject.body.reviewHistory[1].decision === "Rejected" &&
        adminReject.body.reviewHistory[1].comment === null &&
        adminReject.body.reviewHistory[1].reviewerUserId === me?.id,
      `status=${adminReject.response.status}, body=${adminReject.body?.status ?? "-"}`,
    );

    const adminRejectPage = await detailPage(cookie, rejectAdminTx.id);
    check(
      "admin rejection page renders both history decisions and hides review actions",
      adminRejectPage.response.ok &&
        /data-testid="transaction-status"[^>]*>Rejected</.test(adminRejectPage.html) &&
        workflowStepState(adminRejectPage.html, "DepartmentManagerReview") === "done" &&
        workflowStepDecision(adminRejectPage.html, "DepartmentManagerReview") ===
          "Approved" &&
        workflowStepState(adminRejectPage.html, "SystemAdminApproval") === "done" &&
        workflowStepDecision(adminRejectPage.html, "SystemAdminApproval") ===
          "Rejected" &&
        reviewHistoryRows(adminRejectPage.html).length === 2 &&
        reviewHistoryComments(adminRejectPage.html).length === 0 &&
        !adminRejectPage.html.includes('data-testid="review-history-comment"') &&
        !adminRejectPage.html.includes('data-testid="approve-button"') &&
        !adminRejectPage.html.includes('data-testid="reject-button"'),
      `status=${adminRejectPage.response.status}`,
    );
  }
}

if (chainDept?.id) {
  await fetch(`${app}/api/departments/${chainDept.id}/deactivate`, {
    method: "POST",
    headers: { cookie },
  });
}

const invalid = await fetch(`${app}/api/transactions`, {
  method: "POST",
  headers: { "content-type": "application/json", cookie },
  body: JSON.stringify({ subject: "   ", body: "Body" }),
});
check("blank subject is rejected with 400", invalid.status === 400, `status=${invalid.status}`);

const failed = results.filter((r) => !r.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
