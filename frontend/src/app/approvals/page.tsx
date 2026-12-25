import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { listApprovalInbox } from "@/lib/server-transactions";
import {
  formatTransactionDate,
  transactionStepLabel,
} from "@/lib/transaction-display";

export default async function ApprovalsPage() {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  if (!user.permissions.includes("transactions.approve")) {
    return (
      <main className="min-h-screen bg-gray-50 p-6">
        <div className="mx-auto max-w-3xl space-y-6">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <section
            data-testid="approvals-forbidden"
            className="rounded-xl bg-white p-6 shadow"
          >
            <h1 className="text-2xl font-semibold text-gray-900">Approvals</h1>
            <p className="mt-2 text-sm text-gray-600">
              You do not have permission to review transactions. Ask a system administrator
              for access.
            </p>
          </section>
        </div>
      </main>
    );
  }

  const [inbox, departments] = await Promise.all([listApprovalInbox(), listDepartments()]);
  const rows = inbox ?? [];

  function departmentName(departmentId: string | null) {
    if (!departmentId) return "—";
    return departments.find((department) => department.id === departmentId)?.name ?? "Unknown";
  }

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div data-testid="approvals-page" className="mx-auto max-w-4xl space-y-6">
        <header className="space-y-1">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <h1 className="text-2xl font-semibold text-gray-900">Approvals</h1>
          <p className="text-sm text-gray-600">
            Submitted transactions currently assigned to you, newest first.
          </p>
        </header>

        {inbox === null ? (
          <section
            data-testid="approvals-load-failed"
            className="rounded-xl bg-white p-6 text-sm text-red-600 shadow"
          >
            Could not load your approval inbox. Refresh to try again.
          </section>
        ) : inbox.length === 0 ? (
          <section
            data-testid="approvals-empty"
            className="rounded-xl bg-white p-6 text-sm text-gray-600 shadow"
          >
            No transactions are currently assigned to you for review.
          </section>
        ) : (
          <section className="overflow-hidden rounded-xl bg-white shadow">
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <caption className="sr-only">
                  Submitted transactions currently assigned to you for review
                </caption>
                <thead className="bg-gray-50 text-xs uppercase text-gray-500">
                  <tr>
                    <th scope="col" className="px-4 py-3">Subject</th>
                    <th scope="col" className="px-4 py-3">Current step</th>
                    <th scope="col" className="px-4 py-3">Department</th>
                    <th scope="col" className="px-4 py-3">Created</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((transaction) => (
                    <tr
                      key={transaction.id}
                      data-testid="approval-row"
                      data-transaction-id={transaction.id}
                      data-step={transaction.currentStep ?? ""}
                      className="border-t border-gray-100"
                    >
                      <td className="px-4 py-3">
                        <Link
                          href={`/transactions/${transaction.id}`}
                          data-testid="approval-link"
                          className="text-blue-600 hover:underline"
                        >
                          {transaction.subject}
                        </Link>
                      </td>
                      <td className="px-4 py-3 text-gray-700">
                        <span data-testid="approval-step">
                          {transactionStepLabel(transaction.currentStep)}
                        </span>
                      </td>
                      <td className="px-4 py-3 text-gray-700">
                        <span data-testid="approval-department">
                          {departmentName(transaction.departmentId)}
                        </span>
                      </td>
                      <td className="px-4 py-3 text-gray-700">
                        <time
                          data-testid="approval-created"
                          dateTime={transaction.createdAtUtc}
                        >
                          {formatTransactionDate(transaction.createdAtUtc)}
                        </time>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </section>
        )}
      </div>
    </main>
  );
}
