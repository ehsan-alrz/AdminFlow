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

  const approve = await fetch(`${app}/api/transactions/${createdBody.id}/approve`, {
    method: "POST",
    headers: { cookie },
  });
  const approvedBody = approve.ok ? await approve.json() : null;
  check(
    "approve returns the approved transaction",
    approve.status === 200 && approvedBody?.status === "Approved",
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
      "reject returns the rejected transaction",
      reject.status === 200 && rejectedBody?.status === "Rejected",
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

const invalid = await fetch(`${app}/api/transactions`, {
  method: "POST",
  headers: { "content-type": "application/json", cookie },
  body: JSON.stringify({ subject: "   ", body: "Body" }),
});
check("blank subject is rejected with 400", invalid.status === 400, `status=${invalid.status}`);

const failed = results.filter((r) => !r.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
