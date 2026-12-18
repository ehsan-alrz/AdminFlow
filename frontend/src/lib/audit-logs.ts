export type AuditEntry = {
  id: string;
  occurredAtUtc: string;
  actorEmail: string;
  action: string;
  entityType: string;
  entityId: string;
  summary: string;
};

/** Formats an API UTC timestamp as `YYYY-MM-DD HH:mm:ss UTC`. */
export function formatAuditTimestamp(occurredAtUtc: string): string {
  const date = new Date(occurredAtUtc);
  if (Number.isNaN(date.getTime())) return occurredAtUtc;

  return `${date.toISOString().slice(0, 19).replace("T", " ")} UTC`;
}
