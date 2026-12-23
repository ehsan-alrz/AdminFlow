import { apiGet } from "@/lib/server-api";
import type { AuditLogPage, AuditLogQuery } from "@/lib/audit-logs";

/** Server-side paged audit log query; null when the session is missing or the API fails. */
export async function listAuditLogs(
  query: AuditLogQuery = {},
): Promise<AuditLogPage | null> {
  const search = new URLSearchParams();
  for (const key of ["page", "pageSize", "action", "entityType"] as const) {
    const value = query[key];
    if (value === undefined) continue;
    const text = String(value).trim();
    if (text === "") continue;
    search.set(key, text);
  }

  const queryString = search.toString();
  const response = await apiGet(
    queryString ? `/api/audit-logs?${queryString}` : "/api/audit-logs",
  );
  if (!response?.ok) return null;

  return (await response.json()) as AuditLogPage;
}
