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

function auditItems(body) {
  return body && Array.isArray(body.items) ? body.items : [];
}

function expectedCaption(pageNumber, totalPages, totalCount) {
  return `Page ${pageNumber} of ${totalPages} | ${totalCount} matching ${
    totalCount === 1 ? "entry" : "entries"
  }`;
}

function captionText(html) {
  const content =
    html.match(/data-testid="audit-logs-caption"[^>]*>([\s\S]*?)<\/p>/)?.[1] ?? "";
  return content.replace(/<!--[\s\S]*?-->/g, "").replace(/<[^>]+>/g, "").trim();
}

function filterFormHtml(html) {
  return (
    html.match(/<form\b[^>]*data-testid="audit-logs-filters"[^>]*>[\s\S]*?<\/form>/)?.[0] ?? ""
  );
}

function linkHref(html, testId) {
  const tags = html.match(/<a\b[^>]*>/g) ?? [];
  const tag = tags.find((candidate) => candidate.includes(`data-testid="${testId}"`));
  const href = tag?.match(/\bhref="([^"]*)"/)?.[1];
  return href ? href.replaceAll("&amp;", "&") : null;
}

function auditRowTags(html) {
  return [...html.matchAll(/<tr\b[^>]*data-testid="audit-log-row"[^>]*>/g)].map(
    (match) => match[0],
  );
}

function rowAttribute(tag, name) {
  const prefix = name.startsWith("data-") ? name : `data-${name}`;
  return tag.match(new RegExp(`\\b${prefix}="([^"]*)"`))?.[1] ?? "";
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

const initialLogs = await api(admin.cookie, "/api/audit-logs");
if (initialLogs.response.status === 200 && initialLogs.body?.totalCount === 0) {
  const initialPage = await page(admin.cookie, "/audit-logs");
  check(
    "empty audit log returns zero totals and renders the empty state",
    initialLogs.body.page === 1 &&
      initialLogs.body.pageSize === 25 &&
      initialLogs.body.totalPages === 0 &&
      auditItems(initialLogs.body).length === 0 &&
      initialPage.response.ok &&
      initialPage.html.includes('data-testid="audit-logs-empty"') &&
      !initialPage.html.includes('data-testid="audit-log-row"'),
    `total=${initialLogs.body.totalCount}, status=${initialPage.response.status}`,
  );
}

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
    const adminBody = adminLogs.body;
    const entries = auditItems(adminBody);
    const findEntry = (action, entityId) =>
      entries.find((entry) => entry.action === action && entry.entityId === entityId);

    check(
      "API returns the paged audit log shape with totals",
      adminLogs.response.status === 200 &&
        Boolean(adminBody) &&
        typeof adminBody === "object" &&
        !Array.isArray(adminBody) &&
        Array.isArray(adminBody.items) &&
        adminBody.page === 1 &&
        adminBody.pageSize === 25 &&
        Number.isInteger(adminBody.totalCount) &&
        adminBody.totalCount >= entries.length &&
        adminBody.totalPages === Math.ceil(adminBody.totalCount / adminBody.pageSize),
      `page=${adminBody?.page}, pageSize=${adminBody?.pageSize}, total=${adminBody?.totalCount}, totalPages=${adminBody?.totalPages}`,
    );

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

    const defaultTotal = adminBody.totalCount;
    const defaultTotalPages = adminBody.totalPages;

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

    check(
      "audit log page shows the pager caption and labeled filter controls",
      adminPage.response.ok &&
        captionText(adminPage.html) === expectedCaption(1, defaultTotalPages, defaultTotal) &&
        adminPage.html.includes('data-testid="audit-logs-filters"') &&
        adminPage.html.includes('for="audit-log-action"') &&
        adminPage.html.includes('id="audit-log-action"') &&
        adminPage.html.includes('for="audit-log-entity-type"') &&
        adminPage.html.includes('id="audit-log-entity-type"') &&
        adminPage.html.includes('<option value="user.created"') &&
        adminPage.html.includes('<option value="Transaction"'),
      `caption="${captionText(adminPage.html)}"`,
    );

    const filtersForm = filterFormHtml(adminPage.html);
    const filtersFormTag = filtersForm.match(/^<form\b[^>]*>/)?.[0] ?? "";
    check(
      "audit log filter form is a GET form to /audit-logs without page inputs",
      filtersFormTag.includes('method="get"') &&
        filtersFormTag.includes('action="/audit-logs"') &&
        filtersForm.includes('name="action"') &&
        filtersForm.includes('name="entityType"') &&
        !/\bname="page"/.test(filtersForm) &&
        !/\bname="pageSize"/.test(filtersForm),
      `tag=${filtersFormTag}`,
    );

    const apiPage1 = await api(admin.cookie, "/api/audit-logs?page=1&pageSize=2");
    const apiPage2 = await api(admin.cookie, "/api/audit-logs?page=2&pageSize=2");
    const apiPage1Items = auditItems(apiPage1.body);
    const apiPage2Items = auditItems(apiPage2.body);
    const apiPage1Ids = apiPage1Items.map((entry) => entry.id);
    const apiPage2Ids = apiPage2Items.map((entry) => entry.id);
    const expectedTotalPagesSize2 = Math.ceil(defaultTotal / 2);
    check(
      "API pages audit entries without overlap and reports consistent totals",
      apiPage1.response.status === 200 &&
        apiPage2.response.status === 200 &&
        apiPage1Items.length === 2 &&
        apiPage2Items.length === 2 &&
        apiPage1.body.page === 1 &&
        apiPage2.body.page === 2 &&
        apiPage1.body.pageSize === 2 &&
        apiPage2.body.pageSize === 2 &&
        apiPage1.body.totalCount === defaultTotal &&
        apiPage2.body.totalCount === defaultTotal &&
        apiPage1.body.totalPages === expectedTotalPagesSize2 &&
        apiPage2.body.totalPages === expectedTotalPagesSize2 &&
        apiPage1Ids.every((id) => !apiPage2Ids.includes(id)),
      `total=${apiPage1.body?.totalCount}, pages=${apiPage1.body?.totalPages}`,
    );

    const pastEndPageNumber = expectedTotalPagesSize2 + 1;
    const pastEndApi = await api(
      admin.cookie,
      `/api/audit-logs?page=${pastEndPageNumber}&pageSize=2`,
    );
    check(
      "API returns an empty page past the end with the requested page and accurate totals",
      pastEndApi.response.status === 200 &&
        auditItems(pastEndApi.body).length === 0 &&
        pastEndApi.body.page === pastEndPageNumber &&
        pastEndApi.body.pageSize === 2 &&
        pastEndApi.body.totalCount === defaultTotal &&
        pastEndApi.body.totalPages === expectedTotalPagesSize2,
      `status=${pastEndApi.response.status}, page=${pastEndPageNumber}`,
    );

    const userCreatedLogs = await api(admin.cookie, "/api/audit-logs?action=USER.CREATED");
    const userCreatedItems = auditItems(userCreatedLogs.body);
    const userCreatedTotal = userCreatedLogs.body?.totalCount ?? 0;
    check(
      "API filters audit entries by action case-insensitively and exactly",
      userCreatedLogs.response.status === 200 &&
        userCreatedItems.length > 0 &&
        userCreatedItems.every((entry) => entry.action === "user.created") &&
        userCreatedItems.some((entry) => entry.entityId === target.id) &&
        userCreatedLogs.body.totalPages === Math.ceil(userCreatedTotal / 25),
      `total=${userCreatedLogs.body?.totalCount}`,
    );

    const transactionLogs = await api(admin.cookie, "/api/audit-logs?entityType=transaction");
    const transactionItems = auditItems(transactionLogs.body);
    const transactionTotal = transactionLogs.body?.totalCount ?? 0;
    check(
      "API filters audit entries by entity type case-insensitively",
      transactionLogs.response.status === 200 &&
        transactionItems.length > 0 &&
        transactionItems.every((entry) => entry.entityType === "Transaction") &&
        transactionItems.some((entry) => entry.entityId === transaction.id) &&
        transactionLogs.body.totalPages === Math.ceil(transactionTotal / 25),
      `total=${transactionLogs.body?.totalCount}`,
    );

    const combinedLogs = await api(
      admin.cookie,
      "/api/audit-logs?action=%20user.deactivated%20&entityType=%20USER%20",
    );
    const combinedItems = auditItems(combinedLogs.body);
    check(
      "API trims and combines action and entity-type filters",
      combinedLogs.response.status === 200 &&
        combinedItems.length > 0 &&
        combinedItems.every(
          (entry) => entry.action === "user.deactivated" && entry.entityType === "User",
        ) &&
        combinedItems.some((entry) => entry.entityId === target.id),
      `total=${combinedLogs.body?.totalCount}`,
    );

    const blankFilterLogs = await api(admin.cookie, "/api/audit-logs?action=%20%20&entityType=");
    check(
      "blank audit filters are ignored",
      blankFilterLogs.response.status === 200 &&
        blankFilterLogs.body.page === 1 &&
        blankFilterLogs.body.pageSize === 25 &&
        blankFilterLogs.body.totalCount === defaultTotal &&
        auditItems(blankFilterLogs.body).length === Math.min(25, defaultTotal),
      `total=${blankFilterLogs.body?.totalCount}`,
    );

    const noMatchLogs = await api(admin.cookie, "/api/audit-logs?action=does.not.exist");
    check(
      "non-matching audit filter returns an empty page with zero total pages",
      noMatchLogs.response.status === 200 &&
        noMatchLogs.body.page === 1 &&
        noMatchLogs.body.pageSize === 25 &&
        noMatchLogs.body.totalCount === 0 &&
        noMatchLogs.body.totalPages === 0 &&
        auditItems(noMatchLogs.body).length === 0,
      `status=${noMatchLogs.response.status}`,
    );

    const badPageLogs = await api(admin.cookie, "/api/audit-logs?page=0");
    const badSizeLogs = await api(admin.cookie, "/api/audit-logs?pageSize=101");
    check(
      "invalid audit paging queries return 400 with a message",
      badPageLogs.response.status === 400 &&
        typeof badPageLogs.body?.message === "string" &&
        badPageLogs.body.message.length > 0 &&
        badSizeLogs.response.status === 400 &&
        typeof badSizeLogs.body?.message === "string" &&
        badSizeLogs.body.message.length > 0,
      `statuses=${badPageLogs.response.status}/${badSizeLogs.response.status}`,
    );
    const badNumberLogs = await api(admin.cookie, "/api/audit-logs?page=abc");
    check(
      "non-numeric audit paging query returns 400 with a message",
      badNumberLogs.response.status === 400 &&
        typeof badNumberLogs.body?.message === "string" &&
        badNumberLogs.body.message.length > 0,
      `status=${badNumberLogs.response.status}`,
    );

    const pagedPage1 = await page(admin.cookie, "/audit-logs?page=1&pageSize=2");
    const pagedRows1 = auditRowTags(pagedPage1.html);
    const pagedIds1 = pagedRows1.map((row) => rowAttribute(row, "data-entry-id"));
    const pagedNextHref = linkHref(pagedPage1.html, "audit-logs-next");
    check(
      "audit log page renders a paged slice with caption and Next link",
      pagedPage1.response.ok &&
        pagedRows1.length === 2 &&
        pagedIds1.join(",") === apiPage1Ids.join(",") &&
        captionText(pagedPage1.html) ===
          expectedCaption(1, expectedTotalPagesSize2, defaultTotal) &&
        pagedNextHref === "/audit-logs?page=2&pageSize=2",
      `rows=${pagedRows1.length}, next=${pagedNextHref}`,
    );

    const pagedPage2 = pagedNextHref ? await page(admin.cookie, pagedNextHref) : null;
    const pagedRows2 = pagedPage2 ? auditRowTags(pagedPage2.html) : [];
    const pagedIds2 = pagedRows2.map((row) => rowAttribute(row, "data-entry-id"));
    check(
      "following Next renders the next page without overlapping rows and preserves page size",
      Boolean(pagedPage2?.response.ok) &&
        pagedRows2.length === 2 &&
        pagedIds2.join(",") === apiPage2Ids.join(",") &&
        pagedIds2.every((id) => !pagedIds1.includes(id)) &&
        captionText(pagedPage2.html) ===
          expectedCaption(2, expectedTotalPagesSize2, defaultTotal) &&
        linkHref(pagedPage2.html, "audit-logs-previous") ===
          "/audit-logs?page=1&pageSize=2" &&
        linkHref(pagedPage2.html, "audit-logs-next") === "/audit-logs?page=3&pageSize=2",
      `rows=${pagedRows2.length}, caption="${captionText(pagedPage2?.html ?? "")}"`,
    );

    const actionPage = await page(admin.cookie, "/audit-logs?action=user.created");
    const actionRows = auditRowTags(actionPage.html);
    check(
      "action filter page renders only matching rows and reports the matching total",
      actionPage.response.ok &&
        actionRows.length === Math.min(25, userCreatedTotal) &&
        actionRows.length > 0 &&
        actionRows.every((row) => rowAttribute(row, "data-action") === "user.created") &&
        actionPage.html.includes(targetEmail) &&
        captionText(actionPage.html) ===
          expectedCaption(1, Math.ceil(userCreatedTotal / 25), userCreatedTotal),
      `rows=${actionRows.length}, caption="${captionText(actionPage.html)}"`,
    );

    const entityPage = await page(admin.cookie, "/audit-logs?entityType=transaction");
    const entityRows = auditRowTags(entityPage.html);
    check(
      "entity-type filter page renders only matching rows",
      entityPage.response.ok &&
        entityRows.length === Math.min(25, transactionTotal) &&
        entityRows.length > 0 &&
        entityRows.every((row) => rowAttribute(row, "data-entity-type") === "Transaction") &&
        entityPage.html.includes(transactionSubject) &&
        captionText(entityPage.html) ===
          expectedCaption(1, Math.ceil(transactionTotal / 25), transactionTotal),
      `rows=${entityRows.length}, caption="${captionText(entityPage.html)}"`,
    );

    const noMatchPage = await page(
      admin.cookie,
      "/audit-logs?action=user.created&entityType=Transaction",
    );
    const clearHref = linkHref(noMatchPage.html, "audit-logs-clear-filters");
    check(
      "filtered page with no matches shows the no-match state and a clear-filters link",
      noMatchPage.response.ok &&
        noMatchPage.html.includes('data-testid="audit-logs-no-match"') &&
        !noMatchPage.html.includes('data-testid="audit-log-row"') &&
        noMatchPage.html.includes("No audit entries match the selected filters.") &&
        noMatchPage.html.includes('data-testid="audit-logs-form-clear"') &&
        clearHref === "/audit-logs",
      `status=${noMatchPage.response.status}, clear=${clearHref}`,
    );

    const clearedPage = clearHref ? await page(admin.cookie, clearHref) : null;
    const clearedRows = clearedPage ? auditRowTags(clearedPage.html) : [];
    check(
      "clearing filters restores the unfiltered audit log page",
      Boolean(clearedPage?.response.ok) &&
        clearedRows.length === Math.min(25, defaultTotal) &&
        !clearedPage.html.includes('data-testid="audit-logs-no-match"') &&
        captionText(clearedPage.html) === expectedCaption(1, defaultTotalPages, defaultTotal),
      `rows=${clearedRows.length}`,
    );

    const filteredPage1 = await page(admin.cookie, "/audit-logs?action=user.created&pageSize=1");
    const filteredRows1 = auditRowTags(filteredPage1.html);
    const filteredNextHref = linkHref(filteredPage1.html, "audit-logs-next");
    check(
      "filtered pager links preserve the active action filter and page size",
      filteredPage1.response.ok &&
        filteredRows1.length === 1 &&
        rowAttribute(filteredRows1[0] ?? "", "data-action") === "user.created" &&
        filteredNextHref === "/audit-logs?action=user.created&page=2&pageSize=1" &&
        captionText(filteredPage1.html) ===
          expectedCaption(1, userCreatedTotal, userCreatedTotal),
      `next=${filteredNextHref}, caption="${captionText(filteredPage1.html)}"`,
    );

    const filteredPage2 = filteredNextHref
      ? await page(admin.cookie, filteredNextHref)
      : null;
    const filteredRows2 = filteredPage2 ? auditRowTags(filteredPage2.html) : [];
    check(
      "following a filtered Next link keeps the filter and advances to different rows",
      Boolean(filteredPage2?.response.ok) &&
        filteredRows2.length === 1 &&
        rowAttribute(filteredRows2[0] ?? "", "data-action") === "user.created" &&
        rowAttribute(filteredRows2[0] ?? "", "data-entry-id") !==
          rowAttribute(filteredRows1[0] ?? "", "data-entry-id") &&
        captionText(filteredPage2.html) ===
          expectedCaption(2, userCreatedTotal, userCreatedTotal) &&
        linkHref(filteredPage2.html, "audit-logs-previous") ===
          "/audit-logs?action=user.created&page=1&pageSize=1",
      `rows=${filteredRows2.length}, caption="${captionText(filteredPage2?.html ?? "")}"`,
    );

    const formSubmitPage = await page(admin.cookie, "/audit-logs?action=user.created&entityType=");
    const formSubmitRows = auditRowTags(formSubmitPage.html);
    check(
      "filter form query submitted from a later page resets to page 1",
      formSubmitPage.response.ok &&
        formSubmitRows.length === Math.min(25, userCreatedTotal) &&
        formSubmitRows.every((row) => rowAttribute(row, "data-action") === "user.created") &&
        captionText(formSubmitPage.html) ===
          expectedCaption(1, Math.ceil(userCreatedTotal / 25), userCreatedTotal) &&
        !/\bname="page"/.test(filterFormHtml(formSubmitPage.html)),
      `rows=${formSubmitRows.length}, caption="${captionText(formSubmitPage.html)}"`,
    );

    const pastEndPage = await page(
      admin.cookie,
      `/audit-logs?page=${pastEndPageNumber}&pageSize=2`,
    );
    check(
      "page past the end renders safely with the pager and a link back to the last page",
      pastEndPage.response.ok &&
        !pastEndPage.html.includes('data-testid="audit-log-row"') &&
        pastEndPage.html.includes('data-testid="audit-logs-empty-page"') &&
        captionText(pastEndPage.html) ===
          expectedCaption(pastEndPageNumber, expectedTotalPagesSize2, defaultTotal) &&
        linkHref(pastEndPage.html, "audit-logs-previous") ===
          `/audit-logs?page=${expectedTotalPagesSize2}&pageSize=2`,
      `status=${pastEndPage.response.status}, caption="${captionText(pastEndPage.html)}"`,
    );

    const badQueryPage = await page(admin.cookie, "/audit-logs?page=abc");
    const outOfRangePage = await page(admin.cookie, "/audit-logs?pageSize=500");
    check(
      "invalid audit log URLs do not cause a server error",
      badQueryPage.response.status === 200 &&
        badQueryPage.html.includes('data-testid="audit-logs-load-failed"') &&
        outOfRangePage.response.status === 200 &&
        outOfRangePage.html.includes('data-testid="audit-logs-load-failed"'),
      `statuses=${badQueryPage.response.status}/${outOfRangePage.response.status}`,
    );

    const adminDashboard = await page(admin.cookie, "/");
    check(
      "admin dashboard links to the audit log",
      adminDashboard.response.ok && adminDashboard.html.includes('href="/audit-logs"'),
      `status=${adminDashboard.response.status}`,
    );

    if (auditorSession) {
      const auditorLogs = await api(auditorSession.cookie, "/api/audit-logs");
      const auditorEntries = auditItems(auditorLogs.body);
      check(
        "auditor can read the paged audit log API",
        auditorLogs.response.status === 200 &&
          auditorLogs.body?.page === 1 &&
          auditorLogs.body?.pageSize === 25 &&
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
      const employeeFilteredLogs = await api(
        employeeSession.cookie,
        "/api/audit-logs?page=1&pageSize=5&action=user.created",
      );
      check(
        "employee gets 403 from the audit log API",
        employeeLogs.response.status === 403 && employeeFilteredLogs.response.status === 403,
        `statuses=${employeeLogs.response.status}/${employeeFilteredLogs.response.status}`,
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
