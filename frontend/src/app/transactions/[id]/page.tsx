import Link from "next/link";
import { notFound, redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { getTransaction } from "@/lib/server-transactions";
import { formatTransactionDate, transactionStatusClass } from "@/lib/transaction-display";
import { TransactionActions } from "@/components/transaction-actions";

export default async function TransactionDetailPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  const { id } = await params;
  const [transaction, departments] = await Promise.all([getTransaction(id), listDepartments()]);

  if (!transaction) {
    notFound();
  }

  const department = transaction.departmentId
    ? (departments.find((item) => item.id === transaction.departmentId)?.name ?? "Unknown")
    : "—";

  const requestedBy =
    transaction.createdByUserId === user.id
      ? `${user.fullName} (you)`
      : `User ${transaction.createdByUserId.slice(0, 8)}…`;

  const canReview =
    user.permissions.includes("transactions.approve") &&
    transaction.status === "Submitted";

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div className="mx-auto max-w-3xl space-y-6">
        <header className="space-y-1">
          <Link href="/transactions" className="text-sm text-blue-600 hover:underline">
            ← Transactions
          </Link>
          <div className="flex flex-wrap items-center gap-3">
            <h1
              className="text-2xl font-semibold text-gray-900"
              data-testid="transaction-subject"
            >
              {transaction.subject}
            </h1>
            <span
              data-testid="transaction-status"
              className={`rounded-full px-2.5 py-1 text-xs ${transactionStatusClass(
                transaction.status,
              )}`}
            >
              {transaction.status}
            </span>
          </div>
        </header>

        <section className="space-y-4 rounded-xl bg-white p-6 shadow">
          <dl className="grid gap-4 text-sm sm:grid-cols-2">
            <div>
              <dt className="text-xs uppercase text-gray-500">Created</dt>
              <dd className="text-gray-900">
                {formatTransactionDate(transaction.createdAtUtc)}
              </dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Department</dt>
              <dd className="text-gray-900">{department}</dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Requested by</dt>
              <dd className="text-gray-900" title={transaction.createdByUserId}>
                {requestedBy}
              </dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Reference</dt>
              <dd className="font-mono text-xs text-gray-700">{transaction.id}</dd>
            </div>
          </dl>

          <div className="border-t border-gray-100 pt-4">
            <h2 className="text-xs uppercase text-gray-500">Details</h2>
            <p className="mt-2 whitespace-pre-wrap text-gray-900">{transaction.body}</p>
          </div>
        </section>

        {canReview && <TransactionActions transactionId={transaction.id} />}
      </div>
    </main>
  );
}
