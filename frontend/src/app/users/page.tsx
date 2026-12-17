import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { listUsers } from "@/lib/server-users";
import { UsersManager } from "@/components/users-manager";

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

        <UsersManager
          initial={users}
          departments={activeDepartments}
          currentUserId={user.id}
        />
      </div>
    </main>
  );
}
