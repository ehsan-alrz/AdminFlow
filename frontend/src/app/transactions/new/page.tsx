import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { TransactionForm } from "@/components/transaction-form";

export default async function NewTransactionPage() {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  const canCreate = user.permissions.includes("transactions.create");

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div className="mx-auto max-w-3xl space-y-6">
        <header className="space-y-1">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <h1 className="text-2xl font-semibold text-gray-900">New transaction</h1>
          <p className="text-sm text-gray-600">
            Submit a request for review. It is recorded against your account and department.
          </p>
        </header>

        {canCreate ? (
          <TransactionForm />
        ) : (
          <p role="status" className="rounded-xl bg-white p-6 text-sm text-gray-700 shadow">
            You do not have permission to create transactions.
          </p>
        )}
      </div>
    </main>
  );
}
