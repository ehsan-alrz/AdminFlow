"use client";

import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import {
  createTransaction,
  TransactionApiError,
  type Transaction,
} from "@/lib/transactions";

export function TransactionForm() {
  const router = useRouter();
  const [subject, setSubject] = useState("");
  const [body, setBody] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [created, setCreated] = useState<Transaction | null>(null);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setError(null);
    setBusy(true);

    try {
      const transaction = await createTransaction({ subject, body });
      setCreated(transaction);
      setSubject("");
      setBody("");
    } catch (cause) {
      if (cause instanceof TransactionApiError && cause.status === 401) {
        router.push("/login");
        return;
      }
      setError(cause instanceof Error ? cause.message : "Something went wrong.");
    } finally {
      setBusy(false);
    }
  }

  if (created) {
    return (
      <section className="space-y-4 rounded-xl bg-white p-6 shadow">
        <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-500">
          Transaction submitted
        </h2>
        <dl className="grid gap-3 text-sm sm:grid-cols-2">
          <div>
            <dt className="text-xs uppercase text-gray-500">Subject</dt>
            <dd className="text-gray-900">{created.subject}</dd>
          </div>
          <div>
            <dt className="text-xs uppercase text-gray-500">Status</dt>
            <dd className="text-gray-900">{created.status}</dd>
          </div>
          <div className="sm:col-span-2">
            <dt className="text-xs uppercase text-gray-500">Reference</dt>
            <dd className="font-mono text-xs text-gray-700">{created.id}</dd>
          </div>
        </dl>
        <button
          type="button"
          onClick={() => setCreated(null)}
          className="rounded bg-blue-600 px-4 py-2 text-white"
        >
          Submit another
        </button>
      </section>
    );
  }

  return (
    <form onSubmit={onSubmit} className="space-y-4 rounded-xl bg-white p-6 shadow">
      {error && (
        <p role="alert" className="rounded bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </p>
      )}

      <div className="space-y-1">
        <label htmlFor="subject" className="text-xs font-medium uppercase text-gray-500">
          Subject
        </label>
        <input
          id="subject"
          required
          maxLength={200}
          value={subject}
          onChange={(event) => setSubject(event.target.value)}
          placeholder="Short summary"
          className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900"
        />
      </div>

      <div className="space-y-1">
        <label htmlFor="body" className="text-xs font-medium uppercase text-gray-500">
          Details
        </label>
        <textarea
          id="body"
          required
          maxLength={4000}
          rows={8}
          value={body}
          onChange={(event) => setBody(event.target.value)}
          placeholder="Describe the request"
          className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900"
        />
      </div>

      <div className="flex justify-end">
        <button
          type="submit"
          disabled={busy}
          className="rounded bg-blue-600 px-4 py-2 text-white disabled:opacity-60"
        >
          {busy ? "Submitting..." : "Submit transaction"}
        </button>
      </div>
    </form>
  );
}
