import Link from "next/link";
import { notFound, redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { getTransaction } from "@/lib/server-transactions";

const dateFormatter = new Intl.DateTimeFormat("en-GB", {
  dateStyle: "medium",
  timeStyle: "short",
});

const statusClass: Record<string, string> = {
  Submitted: "bg-blue-50 text-blue-700",
  Approved: "bg-green-50 text-green-700",
  Rejected: "bg-red-50 text-red-700",
};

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

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div className="mx-auto max-w-3xl space-y-6">
        <header className="space-y-1">
          <Link href="/transactions" className="text-sm text-blue-600 hover:underline">
            ← Transactions
          </Link>
          <div className="flex flex-wrap items-center gap-3">
            <h1 className="text-2xl font-semibold text-gray-900">{transaction.subject}</h1>
            <span
              className={`rounded-full px-2.5 py-1 text-xs ${
                statusClass[transaction.status] ?? "bg-gray-100 text-gray-600"
              }`}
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
                {dateFormatter.format(new Date(transaction.createdAtUtc))}
              </dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Department</dt>
              <dd className="text-gray-900">{department}</dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Requested by</dt>
              <dd className="font-mono text-xs text-gray-700">{transaction.createdByUserId}</dd>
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
      </div>
    </main>
  );
}
