import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { formatAuditTimestamp } from "@/lib/audit-logs";
import { listAuditLogs } from "@/lib/server-audit-logs";

export default async function AuditLogsPage() {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  const canRead = user.permissions.includes("auditlogs.read");

  if (!canRead) {
    return (
      <main className="min-h-screen bg-gray-50 p-6">
        <div className="mx-auto max-w-3xl space-y-6">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <section
            data-testid="audit-logs-forbidden"
            className="rounded-xl bg-white p-6 shadow"
          >
            <h1 className="text-2xl font-semibold text-gray-900">Audit logs</h1>
            <p className="mt-2 text-sm text-gray-600">
              You do not have permission to view the audit log. Ask a system administrator
              for access.
            </p>
          </section>
        </div>
      </main>
    );
  }

  const entries = await listAuditLogs();

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div data-testid="audit-logs-page" className="mx-auto max-w-6xl space-y-6">
        <header className="space-y-1">
          <Link href="/" className="text-sm text-blue-600 hover:underline">
            ← Dashboard
          </Link>
          <h1 className="text-2xl font-semibold text-gray-900">Audit logs</h1>
          <p className="text-sm text-gray-600">
            Recorded user, department and transaction actions, newest first.
          </p>
        </header>

        {entries === null ? (
          <section
            data-testid="audit-logs-load-failed"
            className="rounded-xl bg-white p-6 text-sm text-red-600 shadow"
          >
            Could not load the audit log. Refresh to try again.
          </section>
        ) : entries.length === 0 ? (
          <section
            data-testid="audit-logs-empty"
            className="rounded-xl bg-white p-6 text-sm text-gray-600 shadow"
          >
            No audit entries have been recorded yet.
          </section>
        ) : (
          <div className="overflow-x-auto rounded-xl bg-white shadow">
            <table className="min-w-full divide-y divide-gray-200 text-left text-sm">
              <thead className="bg-gray-50 text-xs uppercase tracking-wide text-gray-500">
                <tr>
                  <th scope="col" className="px-4 py-3 font-medium">
                    When (UTC)
                  </th>
                  <th scope="col" className="px-4 py-3 font-medium">
                    Actor
                  </th>
                  <th scope="col" className="px-4 py-3 font-medium">
                    Action
                  </th>
                  <th scope="col" className="px-4 py-3 font-medium">
                    Entity
                  </th>
                  <th scope="col" className="px-4 py-3 font-medium">
                    Summary
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {entries.map((entry) => (
                  <tr key={entry.id} data-testid="audit-log-row">
                    <td className="whitespace-nowrap px-4 py-3 font-mono text-xs text-gray-600">
                      {formatAuditTimestamp(entry.occurredAtUtc)}
                    </td>
                    <td className="px-4 py-3 text-gray-900">{entry.actorEmail}</td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <code className="rounded bg-gray-100 px-1.5 py-0.5 font-mono text-xs text-gray-700">
                        {entry.action}
                      </code>
                    </td>
                    <td className="px-4 py-3 text-gray-700">
                      <span className="block">{entry.entityType}</span>
                      <span className="block font-mono text-xs text-gray-400">
                        {entry.entityId}
                      </span>
                    </td>
                    <td className="px-4 py-3 text-gray-700">{entry.summary}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </main>
  );
}
