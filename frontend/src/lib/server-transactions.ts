import { apiGet } from "@/lib/server-api";
import type { Transaction, TransactionSummary } from "@/lib/transactions";

/** Server-side transaction list; null when the session is missing or the API fails. */
export async function listTransactions(): Promise<TransactionSummary[] | null> {
  const response = await apiGet("/api/transactions");
  if (!response?.ok) return null;

  return (await response.json()) as TransactionSummary[];
}

/** Server-side approval inbox; null when the session is missing or the API fails. */
export async function listApprovalInbox(): Promise<TransactionSummary[] | null> {
  const response = await apiGet("/api/transactions/inbox");
  if (!response?.ok) return null;

  return (await response.json()) as TransactionSummary[];
}

/** Server-side transaction detail; null for a missing or out-of-scope record. */
export async function getTransaction(id: string): Promise<Transaction | null> {
  const response = await apiGet(`/api/transactions/${encodeURIComponent(id)}`);
  if (!response?.ok) return null;

  return (await response.json()) as Transaction;
}
