import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { listUsers } from "@/lib/server-users";
import { UserForm } from "@/components/user-form";

export default async function UsersPage() {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  const canManage = user.permissions.includes("users.manage");

  if (!canManage) {
    return (
      <main className="min-h-screen bg-gray-50 p-6">
        <div className="mx-auto max-w-3xl space-y-6">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <section
            data-testid="users-forbidden"
            className="rounded-xl bg-white p-6 shadow"
          >
            <h1 className="text-2xl font-semibold text-gray-900">Users</h1>
            <p className="mt-2 text-sm text-gray-600">
              You do not have permission to manage users. Ask a system administrator for
              access.
            </p>
          </section>
        </div>
      </main>
    );
  }

  const [users, departments] = await Promise.all([listUsers(), listDepartments()]);
  const activeDepartments = departments.filter((department) => department.isActive);

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div data-testid="users-page" className="mx-auto max-w-4xl space-y-6">
        <header className="space-y-1">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <h1 className="text-2xl font-semibold text-gray-900">Users</h1>
          <p className="text-sm text-gray-600">
            Accounts, roles and department assignments.
          </p>
        </header>

        <UserForm departments={activeDepartments} />

        <section className="overflow-hidden rounded-xl bg-white shadow">
          <table className="w-full text-left text-sm">
            <thead className="bg-gray-50 text-xs uppercase text-gray-500">
              <tr>
                <th className="px-4 py-3">Name</th>
                <th className="px-4 py-3">Email</th>
                <th className="px-4 py-3">Role</th>
                <th className="px-4 py-3">Department</th>
              </tr>
            </thead>
            <tbody>
              {users.length === 0 && (
                <tr>
                  <td colSpan={4} className="px-4 py-8 text-center text-gray-500">
                    No users yet.
                  </td>
                </tr>
              )}
              {users.map((row) => (
                <tr key={row.id} className="border-t border-gray-100">
                  <td className="px-4 py-3 text-gray-900">{row.fullName}</td>
                  <td className="px-4 py-3 text-gray-700">{row.email}</td>
                  <td className="px-4 py-3">
                    <span className="rounded-full bg-blue-50 px-2.5 py-1 text-xs text-blue-700">
                      {row.role || "No role"}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-gray-700">
                    {row.departmentName ?? "—"}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      </div>
    </main>
  );
}
