import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { DepartmentsManager } from "@/components/departments-manager";

export default async function DepartmentsPage() {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  const departments = await listDepartments();
  const canManage = user.permissions.includes("departments.manage");

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div className="mx-auto max-w-4xl space-y-6">
        <header className="space-y-1">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <h1 className="text-2xl font-semibold text-gray-900">Departments</h1>
          <p className="text-sm text-gray-600">
            Organizational units used to scope transactions and access.
          </p>
        </header>

        <DepartmentsManager initial={departments} canManage={canManage} />
      </div>
    </main>
  );
}
