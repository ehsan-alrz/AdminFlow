"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import {
  reviewTransaction,
  TransactionApiError,
  type ReviewAction,
} from "@/lib/transactions";

export function TransactionActions({ transactionId }: { transactionId: string }) {
  const router = useRouter();
  const [busy, setBusy] = useState<ReviewAction | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function review(action: ReviewAction) {
    setError(null);
    setBusy(action);

    try {
      await reviewTransaction(transactionId, action);
      router.refresh();
    } catch (cause) {
      if (cause instanceof TransactionApiError && cause.status === 401) {
        router.push("/login");
        return;
      }
      setError(cause instanceof Error ? cause.message : "Something went wrong.");
    } finally {
      setBusy(null);
    }
  }

  return (
    <section className="space-y-3 rounded-xl bg-white p-6 shadow">
      <h2 className="text-xs uppercase text-gray-500">Review</h2>
      {error && (
        <p role="alert" className="rounded bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex flex-wrap gap-3">
        <button
          type="button"
          data-testid="approve-button"
          onClick={() => review("approve")}
          disabled={busy !== null}
          className="rounded bg-green-600 px-4 py-2 text-sm text-white disabled:opacity-60"
        >
          {busy === "approve" ? "Approving..." : "Approve"}
        </button>
        <button
          type="button"
          data-testid="reject-button"
          onClick={() => review("reject")}
          disabled={busy !== null}
          className="rounded bg-red-600 px-4 py-2 text-sm text-white disabled:opacity-60"
        >
          {busy === "reject" ? "Rejecting..." : "Reject"}
        </button>
      </div>
    </section>
  );
}
