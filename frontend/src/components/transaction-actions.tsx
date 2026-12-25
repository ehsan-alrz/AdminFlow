"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import {
  REVIEW_COMMENT_MAX_LENGTH,
  reviewTransaction,
  TransactionApiError,
  type ReviewAction,
} from "@/lib/transactions";

export function TransactionActions({ transactionId }: { transactionId: string }) {
  const router = useRouter();
  const [busy, setBusy] = useState<ReviewAction | null>(null);
  const [comment, setComment] = useState("");
  const [error, setError] = useState<string | null>(null);

  async function review(action: ReviewAction) {
    setError(null);
    setBusy(action);

    try {
      await reviewTransaction(transactionId, action, comment);
      setComment("");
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
      <div className="space-y-1">
        <label
          htmlFor="review-comment"
          className="block text-xs font-medium uppercase text-gray-600"
        >
          Comment (optional)
        </label>
        <textarea
          id="review-comment"
          data-testid="review-comment"
          aria-describedby="review-comment-hint"
          value={comment}
          onChange={(event) => setComment(event.target.value)}
          maxLength={REVIEW_COMMENT_MAX_LENGTH}
          rows={3}
          placeholder="Add an optional note for the review history."
          disabled={busy !== null}
          className="w-full rounded border border-gray-300 px-3 py-2 text-sm text-gray-900 disabled:opacity-60"
        />
        <p id="review-comment-hint" className="text-xs text-gray-500">
          Up to {REVIEW_COMMENT_MAX_LENGTH} characters. Included in the review history
          when provided.
        </p>
      </div>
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
