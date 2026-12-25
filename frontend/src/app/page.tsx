import { redirect } from "next/navigation";
import Link from "next/link";
import { getCurrentUser } from "@/lib/auth";
import { SignOutButton } from "@/components/sign-out-button";

export default async function Home() {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div className="mx-auto max-w-3xl space-y-6">
        <header className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h1 className="text-2xl font-semibold text-gray-900">AdminFlow</h1>
            <p className="text-sm text-gray-600">Signed in as {user.fullName}</p>
          </div>
          <div className="flex items-center gap-4">
            {user.permissions.includes("transactions.read") && (
              <Link href="/transactions" className="text-sm text-blue-600 hover:underline">
                Transactions
              </Link>
            )}
            {user.permissions.includes("transactions.approve") && (
              <Link href="/approvals" className="text-sm text-blue-600 hover:underline">
                Approvals
              </Link>
            )}
            {user.permissions.includes("transactions.create") && (
              <Link
                href="/transactions/new"
                className="text-sm text-blue-600 hover:underline"
              >
                New transaction
              </Link>
            )}
            {user.permissions.includes("users.manage") && (
              <Link href="/users" className="text-sm text-blue-600 hover:underline">
                Users
              </Link>
            )}
            {user.permissions.includes("auditlogs.read") && (
              <Link href="/audit-logs" className="text-sm text-blue-600 hover:underline">
                Audit logs
              </Link>
            )}
            <Link href="/departments" className="text-sm text-blue-600 hover:underline">
              Departments
            </Link>
            <SignOutButton />
          </div>
        </header>

        <section className="rounded-xl bg-white p-6 shadow">
          <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-500">
            Account
          </h2>
          <dl className="mt-4 grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs uppercase text-gray-500">Email</dt>
              <dd className="text-gray-900">{user.email}</dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Department</dt>
              <dd className="text-gray-900">
                {user.departmentId ? "Assigned" : "Not assigned"}
              </dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Roles</dt>
              <dd className="mt-1 flex flex-wrap gap-2">
                {user.roles.map((role) => (
                  <span
                    key={role}
                    className="rounded-full bg-blue-50 px-2.5 py-1 text-sm text-blue-700"
                  >
                    {role}
                  </span>
                ))}
              </dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Permissions</dt>
              <dd className="text-gray-900">{user.permissions.length}</dd>
            </div>
          </dl>
        </section>

        <section className="rounded-xl bg-white p-6 shadow">
          <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-500">
            Effective permissions
          </h2>
          <ul className="mt-3 flex flex-wrap gap-2">
            {user.permissions.map((permission) => (
              <li
                key={permission}
                className="rounded border border-gray-200 px-2.5 py-1 font-mono text-xs text-gray-700"
              >
                {permission}
              </li>
            ))}
          </ul>
        </section>
      </div>
    </main>
  );
}
