export type AuditEntry = {
  id: string;
  occurredAtUtc: string;
  actorEmail: string;
  action: string;
  entityType: string;
  entityId: string;
  summary: string;
};

export type AuditLogPage = {
  items: AuditEntry[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export type AuditLogQuery = {
  page?: string | number;
  pageSize?: string | number;
  action?: string;
  entityType?: string;
};

export const AUDIT_ACTIONS = [
  "user.created",
  "user.updated",
  "user.activated",
  "user.deactivated",
  "department.created",
  "department.updated",
  "department.activated",
  "department.deactivated",
  "transaction.created",
  "transaction.step-approved",
  "transaction.approved",
  "transaction.rejected",
] as const;

export const AUDIT_ENTITY_TYPES = ["User", "Department", "Transaction"] as const;

type AuditLogHrefParams = {
  page?: number;
  pageSize?: number;
  action?: string;
  entityType?: string;
};

/** Builds an `/audit-logs` URL, omitting blank filters and defaults. */
export function buildAuditLogsHref(params: AuditLogHrefParams): string {
  const search = new URLSearchParams();
  if (params.action) search.set("action", params.action);
  if (params.entityType) search.set("entityType", params.entityType);
  if (params.page !== undefined) search.set("page", String(params.page));
  if (params.pageSize !== undefined) search.set("pageSize", String(params.pageSize));

  const query = search.toString();
  return query ? `/audit-logs?${query}` : "/audit-logs";
}

/** Formats an API UTC timestamp as `YYYY-MM-DD HH:mm:ss UTC`. */
export function formatAuditTimestamp(occurredAtUtc: string): string {
  const date = new Date(occurredAtUtc);
  if (Number.isNaN(date.getTime())) return occurredAtUtc;

  return `${date.toISOString().slice(0, 19).replace("T", " ")} UTC`;
}
