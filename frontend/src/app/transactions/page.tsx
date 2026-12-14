import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { listTransactions } from "@/lib/server-transactions";

const dateFormatter = new Intl.DateTimeFormat("en-GB", {
  dateStyle: "medium",
  timeStyle: "short",
});

const statusClass: Record<string, string> = {
  Submitted: "bg-blue-50 text-blue-700",
  Approved: "bg-green-50 text-green-700",
  Rejected: "bg-red-50 text-red-700",
};

export default async function TransactionsPage() {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  const [transactions, departments] = await Promise.all([
    listTransactions(),
    listDepartments(),
  ]);
  const rows = transactions ?? [];
  const canCreate = user.permissions.includes("transactions.create");

  function departmentName(departmentId: string | null) {
    if (!departmentId) return "—";
    return departments.find((department) => department.id === departmentId)?.name ?? "Unknown";
  }

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div className="mx-auto max-w-4xl space-y-6">
        <header className="flex flex-wrap items-start justify-between gap-3">
          <div className="space-y-1">
            <Link href="/" className="text-sm text-blue-600 hover:underline">
              ← Dashboard
            </Link>
            <h1 className="text-2xl font-semibold text-gray-900">Transactions</h1>
            <p className="text-sm text-gray-600">
              Requests visible to your role and scope, newest first.
            </p>
          </div>
          {canCreate && (
            <Link
              href="/transactions/new"
              className="rounded bg-blue-600 px-4 py-2 text-sm text-white"
            >
              New transaction
            </Link>
          )}
        </header>

        <section className="overflow-hidden rounded-xl bg-white shadow">
          <table className="w-full text-left text-sm">
            <thead className="bg-gray-50 text-xs uppercase text-gray-500">
              <tr>
                <th className="px-4 py-3">Subject</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3">Created</th>
                <th className="px-4 py-3">Department</th>
              </tr>
            </thead>
            <tbody>
              {rows.length === 0 && (
                <tr>
                  <td colSpan={4} className="px-4 py-8 text-center text-gray-500">
                    No transactions yet.
                  </td>
                </tr>
              )}
              {rows.map((transaction) => (
                <tr key={transaction.id} className="border-t border-gray-100">
                  <td className="px-4 py-3">
                    <Link
                      href={`/transactions/${transaction.id}`}
                      className="text-blue-600 hover:underline"
                    >
                      {transaction.subject}
                    </Link>
                  </td>
                  <td className="px-4 py-3">
                    <span
                      className={`rounded-full px-2.5 py-1 text-xs ${
                        statusClass[transaction.status] ?? "bg-gray-100 text-gray-600"
                      }`}
                    >
                      {transaction.status}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-gray-700">
                    {dateFormatter.format(new Date(transaction.createdAtUtc))}
                  </td>
                  <td className="px-4 py-3 text-gray-700">
                    {departmentName(transaction.departmentId)}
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
