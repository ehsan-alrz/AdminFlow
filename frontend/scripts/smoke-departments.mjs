// Departments smoke test through the Next.js app.
// Requires: API + Next running, and SMOKE_EMAIL / SMOKE_PASSWORD for the write checks.
const app = process.env.APP_URL ?? "http://localhost:3000";
const email = process.env.SMOKE_EMAIL;
const password = process.env.SMOKE_PASSWORD;

const results = [];
function check(name, ok, detail) {
  results.push({ name, ok });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? `  (${detail})` : ""}`);
}

const anon = await fetch(`${app}/departments`, { redirect: "manual" });
check(
  "anonymous /departments redirects to /login",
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
const jsonHeaders = { "content-type": "application/json", cookie };

const page = await fetch(`${app}/departments`, { headers: { cookie }, redirect: "manual" });
const html = page.ok ? await page.text() : "";
check(
  "signed-in /departments renders the departments page",
  page.ok && html.includes("Departments"),
  `status=${page.status}`,
);

const code = `SMK${Math.floor(Math.random() * 90000) + 10000}`;
async function create(name) {
  return fetch(`${app}/api/departments`, {
    method: "POST",
    headers: jsonHeaders,
    body: JSON.stringify({ name, code }),
  });
}

const created = await create("Smoke Department");
const createdBody = created.status === 201 ? await created.json() : null;
check("create department returns 201", created.status === 201, `status=${created.status}`);

if (createdBody) {
  const duplicate = await create("Duplicate Department");
  check("duplicate code is rejected with 409", duplicate.status === 409, `status=${duplicate.status}`);

  const updated = await fetch(`${app}/api/departments/${createdBody.id}`, {
    method: "PUT",
    headers: jsonHeaders,
    body: JSON.stringify({ name: "Smoke Department Renamed", code }),
  });
  const updatedBody = updated.ok ? await updated.json() : null;
  check(
    "update department returns the new name",
    updated.status === 200 && updatedBody?.name === "Smoke Department Renamed",
    `status=${updated.status}`,
  );

  const deactivated = await fetch(`${app}/api/departments/${createdBody.id}/deactivate`, {
    method: "POST",
    headers: { cookie },
  });
  const deactivatedBody = deactivated.ok ? await deactivated.json() : null;
  check(
    "deactivate department",
    deactivated.status === 200 && deactivatedBody?.isActive === false,
    `status=${deactivated.status}`,
  );

  const reactivated = await fetch(`${app}/api/departments/${createdBody.id}/activate`, {
    method: "POST",
    headers: { cookie },
  });
  const reactivatedBody = reactivated.ok ? await reactivated.json() : null;
  check(
    "activate department",
    reactivated.status === 200 && reactivatedBody?.isActive === true,
    `status=${reactivated.status}`,
  );

  const forbidden = await fetch(`${app}/api/departments`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ name: "Anonymous", code: "ANON1" }),
  });
  check("anonymous create is rejected with 401", forbidden.status === 401, `status=${forbidden.status}`);

  // leave the database clean: the created department ends deactivated
  await fetch(`${app}/api/departments/${createdBody.id}/deactivate`, {
    method: "POST",
    headers: { cookie },
  });
}

const failed = results.filter((r) => !r.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
