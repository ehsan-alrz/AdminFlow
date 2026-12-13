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

const anon = await fetch(`${app}/transactions/new`, { redirect: "manual" });
check(
  "anonymous /transactions/new redirects to /login",
  [302, 303, 307, 308].includes(anon.status) &&
    (anon.headers.get("location") ?? "").endsWith("/login"),
  `status=${anon.status}`,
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

const invalid = await fetch(`${app}/api/transactions`, {
  method: "POST",
  headers: { "content-type": "application/json", cookie },
  body: JSON.stringify({ subject: "   ", body: "Body" }),
});
check("blank subject is rejected with 400", invalid.status === 400, `status=${invalid.status}`);

const anonymous = await fetch(`${app}/api/transactions`, {
  method: "POST",
  headers: { "content-type": "application/json" },
  body: JSON.stringify({ subject: "Anonymous", body: "Anonymous" }),
});
check("anonymous create is rejected with 401", anonymous.status === 401, `status=${anonymous.status}`);

const failed = results.filter((r) => !r.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
