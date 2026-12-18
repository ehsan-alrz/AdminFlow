import { apiGet } from "@/lib/server-api";
import type { AuditEntry } from "@/lib/audit-logs";

/** Server-side audit log list; null when the session is missing or the API fails. */
export async function listAuditLogs(): Promise<AuditEntry[] | null> {
  const response = await apiGet("/api/audit-logs");
  if (!response?.ok) return null;

  return (await response.json()) as AuditEntry[];
}
