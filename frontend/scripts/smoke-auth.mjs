// Smoke test for the auth flow through the Next.js app.
// Requires: API on http://localhost:5218, Next dev/build on http://localhost:3000.
// Optional credentials for the authenticated check: SMOKE_EMAIL / SMOKE_PASSWORD.
const app = process.env.APP_URL ?? "http://localhost:3000";
const email = process.env.SMOKE_EMAIL;
const password = process.env.SMOKE_PASSWORD;

const results = [];
function check(name, ok, detail) {
  results.push({ name, ok, detail });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? `  (${detail})` : ""}`);
}

const anonHome = await fetch(`${app}/`, { redirect: "manual" });
const location = anonHome.headers.get("location") ?? "";
check(
  "anonymous / redirects to /login",
  [302, 303, 307, 308].includes(anonHome.status) && location.endsWith("/login"),
  `status=${anonHome.status} location=${location}`,
);

const httpsRedirect = await fetch(`${app}/api/auth/me`, { redirect: "manual" });
check(
  "API calls through the Next proxy are not redirected to HTTPS",
  httpsRedirect.status === 401,
  `status=${httpsRedirect.status} location=${httpsRedirect.headers.get("location") ?? "-"}`,
);

const badLogin = await fetch(`${app}/api/auth/login`, {
  method: "POST",
  headers: { "content-type": "application/json" },
  body: JSON.stringify({ email: "nobody@example.com", password: "wrong-password" }),
});
check("wrong credentials rejected", badLogin.status === 401, `status=${badLogin.status}`);

if (email && password) {
  const login = await fetch(`${app}/api/auth/login`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ email, password }),
  });
  const authCookie = (login.headers.getSetCookie?.() ?? [])
    .find((c) => c.startsWith("adminflow.auth="));
  check("login succeeds and sets auth cookie", login.ok && Boolean(authCookie), `status=${login.status}`);

  if (authCookie) {
    const cookie = authCookie.split(";")[0];
    const home = await fetch(`${app}/`, { headers: { cookie }, redirect: "manual" });
    const body = home.ok ? await home.text() : "";
    const user = login.ok ? await login.json() : null;
    check(
      "authenticated / renders the signed-in user",
      home.ok && user != null && body.includes(user.fullName),
      `status=${home.status}`,
    );

    const logout = await fetch(`${app}/api/auth/logout`, { method: "POST", headers: { cookie } });
    check("logout succeeds", logout.status === 204, `status=${logout.status}`);

    const logoutCookie = (logout.headers.getSetCookie?.() ?? []).find((c) =>
      c.startsWith("adminflow.auth="),
    );
    const logoutCookieLower = (logoutCookie ?? "").toLowerCase();
    check(
      "logout clears the auth cookie",
      Boolean(logoutCookie) &&
        logoutCookie.split(";")[0] === "adminflow.auth=" &&
        (logoutCookieLower.includes("expires=thu, 01 jan 1970") ||
          logoutCookieLower.includes("max-age=0")),
      `set-cookie=${logoutCookie ?? "-"}`,
    );

    const replayMe = await fetch(`${app}/api/auth/me`, {
      headers: { cookie },
      redirect: "manual",
    });
    check(
      "pre-logout cookie is rejected after logout",
      replayMe.status === 401,
      `status=${replayMe.status}`,
    );

    const loginPage = await fetch(`${app}/login`, { headers: { cookie }, redirect: "manual" });
    check(
      "pre-logout cookie no longer redirects /login",
      loginPage.status === 200,
      `status=${loginPage.status} location=${loginPage.headers.get("location") ?? "-"}`,
    );

    const relogin = await fetch(`${app}/api/auth/login`, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ email, password }),
    });
    const reloginCookie = (relogin.headers.getSetCookie?.() ?? [])
      .find((c) => c.startsWith("adminflow.auth="));
    check(
      "fresh login after logout succeeds",
      relogin.ok && Boolean(reloginCookie),
      `status=${relogin.status}`,
    );

    if (reloginCookie) {
      const freshMe = await fetch(`${app}/api/auth/me`, {
        headers: { cookie: reloginCookie.split(";")[0] },
      });
      check("fresh session is accepted", freshMe.status === 200, `status=${freshMe.status}`);
    }
  }
}

const failed = results.filter((r) => !r.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed === 0 ? 0 : 1);
