// Users smoke test through the Next.js app.
// Requires: API + Next running, and SMOKE_EMAIL / SMOKE_PASSWORD for the write checks.
const app = process.env.APP_URL ?? "http://localhost:3000";
const email = process.env.SMOKE_EMAIL;
const password = process.env.SMOKE_PASSWORD;

const results = [];
function check(name, ok, detail) {
  results.push({ name, ok });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? `  (${detail})` : ""}`);
}

const anonPage = await fetch(`${app}/users`, { redirect: "manual" });
check(
  "anonymous /users redirects to /login",
  [302, 303, 307, 308].includes(anonPage.status) &&
    (anonPage.headers.get("location") ?? "").endsWith("/login"),
  `status=${anonPage.status}`,
);

const anonCreate = await fetch(`${app}/api/users`, {
  method: "POST",
  headers: { "content-type": "application/json" },
  body: JSON.stringify({
    email: "anon@example.com",
    fullName: "Anonymous",
    password: "Passw0rd!",
    role: "Auditor",
  }),
});
check(
  "anonymous create is rejected with 401",
  anonCreate.status === 401,
  `status=${anonCreate.status}`,
);

if (!email || !password) {
  console.log("\nSMOKE_EMAIL / SMOKE_PASSWORD not set: write checks skipped");
  process.exit(results.every((r) => r.ok) ? 0 : 1);
}

async function loginAs(candidateEmail, candidatePassword) {
  const response = await fetch(`${app}/api/auth/login`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ email: candidateEmail, password: candidatePassword }),
  });
  const authCookie = (response.headers.getSetCookie?.() ?? []).find((cookie) =>
    cookie.startsWith("adminflow.auth="),
  );
  return response.ok && authCookie ? authCookie.split(";")[0] : null;
}

const adminCookie = await loginAs(email, password);
check("admin login succeeds", Boolean(adminCookie));
if (!adminCookie) process.exit(1);

const jsonHeaders = { "content-type": "application/json", cookie: adminCookie };

const page = await fetch(`${app}/users`, {
  headers: { cookie: adminCookie },
  redirect: "manual",
});
const html = page.ok ? await page.text() : "";
check(
  "signed-in /users renders the users page",
  page.ok && html.includes('data-testid="users-page"'),
  `status=${page.status}`,
);

const suffix = Math.floor(Math.random() * 90000) + 10000;
const departmentCode = `SMK${suffix}`;
const department = await fetch(`${app}/api/departments`, {
  method: "POST",
  headers: jsonHeaders,
  body: JSON.stringify({ name: `Smoke Users Dept ${suffix}`, code: departmentCode }),
});
const departmentBody = department.status === 201 ? await department.json() : null;
check(
  "smoke department is ready for the new user",
  department.status === 201 && Boolean(departmentBody?.id),
  `status=${department.status}`,
);

const employeeEmail = `smk-user-${suffix}@example.com`;
const employeePassword = "Passw0rd!";
const created = await fetch(`${app}/api/users`, {
  method: "POST",
  headers: jsonHeaders,
  body: JSON.stringify({
    email: employeeEmail,
    fullName: "Smoke Employee",
    password: employeePassword,
    role: "Employee",
    departmentId: departmentBody?.id ?? null,
  }),
});
const createdBody = created.status === 201 ? await created.json() : null;
check(
  "create employee returns 201 with the role and department",
  created.status === 201 &&
    createdBody?.role === "Employee" &&
    createdBody?.departmentName === departmentBody?.name,
  `status=${created.status}, role=${createdBody?.role ?? "-"}`,
);

const refreshedPage = await fetch(`${app}/users`, {
  headers: { cookie: adminCookie },
  redirect: "manual",
});
const refreshedHtml = refreshedPage.ok ? await refreshedPage.text() : "";
check(
  "the new user appears in the users page",
  refreshedPage.ok && refreshedHtml.includes(employeeEmail),
  `status=${refreshedPage.status}`,
);

const duplicate = await fetch(`${app}/api/users`, {
  method: "POST",
  headers: jsonHeaders,
  body: JSON.stringify({
    email: employeeEmail.toUpperCase(),
    fullName: "Smoke Employee Again",
    password: employeePassword,
    role: "Auditor",
  }),
});
check("duplicate email is rejected with 409", duplicate.status === 409, `status=${duplicate.status}`);

const overlong = await fetch(`${app}/api/users`, {
  method: "POST",
  headers: jsonHeaders,
  body: JSON.stringify({
    email: `smk-long-${suffix}@example.com`,
    fullName: "x".repeat(201),
    password: employeePassword,
    role: "Auditor",
  }),
});
check(
  "an overlong full name is rejected with 400",
  overlong.status === 400,
  `status=${overlong.status}`,
);

if (createdBody) {
  const employeeCookie = await loginAs(employeeEmail, employeePassword);
  check("the new employee can sign in", Boolean(employeeCookie));

  if (employeeCookie) {
    const forbiddenList = await fetch(`${app}/api/users`, {
      headers: { cookie: employeeCookie },
    });
    check(
      "an employee cannot list users",
      forbiddenList.status === 403,
      `status=${forbiddenList.status}`,
    );

    const forbiddenPage = await fetch(`${app}/users`, {
      headers: { cookie: employeeCookie },
      redirect: "manual",
    });
    const forbiddenHtml = forbiddenPage.ok ? await forbiddenPage.text() : "";
    check(
      "the users page explains the missing permission",
      forbiddenPage.ok && forbiddenHtml.includes('data-testid="users-forbidden"'),
      `status=${forbiddenPage.status}`,
    );
  }
}

if (departmentBody) {
  // leave the database tidy: the smoke department ends deactivated
  await fetch(`${app}/api/departments/${departmentBody.id}/deactivate`, {
    method: "POST",
    headers: { cookie: adminCookie },
  });
}

const failed = results.filter((result) => !result.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
