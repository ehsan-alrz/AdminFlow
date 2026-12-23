import Link from "next/link";
import { redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import {
  AUDIT_ACTIONS,
  AUDIT_ENTITY_TYPES,
  buildAuditLogsHref,
  formatAuditTimestamp,
} from "@/lib/audit-logs";
import { listAuditLogs } from "@/lib/server-audit-logs";

type SearchParams = Record<string, string | string[] | undefined>;

function firstValue(value: string | string[] | undefined): string {
  if (Array.isArray(value)) return value[0] ?? "";
  return value ?? "";
}

export default async function AuditLogsPage({
  searchParams,
}: {
  searchParams: Promise<SearchParams>;
}) {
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

  const params = await searchParams;
  const pageParam = firstValue(params.page).trim();
  const pageSizeParam = firstValue(params.pageSize).trim();
  const action = firstValue(params.action).trim();
  const entityType = firstValue(params.entityType).trim();
  const hasFilters = action !== "" || entityType !== "";

  const result = await listAuditLogs({
    page: pageParam || undefined,
    pageSize: pageSizeParam || undefined,
    action: action || undefined,
    entityType: entityType || undefined,
  });

  const actionOptions: string[] = [...AUDIT_ACTIONS];
  if (action && !actionOptions.includes(action)) actionOptions.push(action);
  const entityTypeOptions: string[] = [...AUDIT_ENTITY_TYPES];
  if (entityType && !entityTypeOptions.includes(entityType)) entityTypeOptions.push(entityType);

  const filterQuery = {
    action: hasFilters ? action : undefined,
    entityType: hasFilters ? entityType : undefined,
  };
  const pagerHref = (page: number) =>
    buildAuditLogsHref({
      page,
      pageSize: result?.pageSize,
      ...filterQuery,
    });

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

        <form
          method="get"
          action="/audit-logs"
          data-testid="audit-logs-filters"
          className="flex flex-wrap items-end gap-4 rounded-xl bg-white p-4 shadow"
        >
          <div className="flex flex-col gap-1">
            <label
              htmlFor="audit-log-action"
              className="text-sm font-medium text-gray-700"
            >
              Action
            </label>
            <select
              key={`action-${action}`}
              id="audit-log-action"
              name="action"
              defaultValue={action}
              className="rounded-lg border border-gray-300 bg-white px-3 py-2 text-sm text-gray-900"
            >
              <option value="">All actions</option>
              {actionOptions.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </div>
          <div className="flex flex-col gap-1">
            <label
              htmlFor="audit-log-entity-type"
              className="text-sm font-medium text-gray-700"
            >
              Entity type
            </label>
            <select
              key={`entity-${entityType}`}
              id="audit-log-entity-type"
              name="entityType"
              defaultValue={entityType}
              className="rounded-lg border border-gray-300 bg-white px-3 py-2 text-sm text-gray-900"
            >
              <option value="">All entity types</option>
              {entityTypeOptions.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </div>
          <button
            type="submit"
            className="rounded-lg bg-blue-600 px-4 py-2 text-sm font-medium text-white hover:bg-blue-700"
          >
            Apply filters
          </button>
          {hasFilters && (
            <Link
              href="/audit-logs"
              data-testid="audit-logs-form-clear"
              className="text-sm text-blue-600 hover:underline"
            >
              Clear filters
            </Link>
          )}
        </form>

        {result === null ? (
          <section
            data-testid="audit-logs-load-failed"
            className="rounded-xl bg-white p-6 text-sm text-red-600 shadow"
          >
            Could not load the audit log. Refresh to try again.
          </section>
        ) : result.items.length === 0 && result.totalCount === 0 ? (
          hasFilters ? (
            <section
              data-testid="audit-logs-no-match"
              className="rounded-xl bg-white p-6 text-sm text-gray-600 shadow"
            >
              <p>No audit entries match the selected filters.</p>
              <Link
                href="/audit-logs"
                data-testid="audit-logs-clear-filters"
                className="mt-2 inline-block text-blue-600 hover:underline"
              >
                Clear filters
              </Link>
            </section>
          ) : (
            <section
              data-testid="audit-logs-empty"
              className="rounded-xl bg-white p-6 text-sm text-gray-600 shadow"
            >
              No audit entries have been recorded yet.
            </section>
          )
        ) : result.items.length === 0 ? (
          <section
            data-testid="audit-logs-empty-page"
            className="rounded-xl bg-white p-6 text-sm text-gray-600 shadow"
          >
            <p>No audit entries on this page.</p>
            <Link
              href={pagerHref(1)}
              data-testid="audit-logs-first-page"
              className="mt-2 inline-block text-blue-600 hover:underline"
            >
              Go to the first page
            </Link>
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
                {result.items.map((entry) => (
                  <tr
                    key={entry.id}
                    data-testid="audit-log-row"
                    data-entry-id={entry.id}
                    data-action={entry.action}
                    data-entity-type={entry.entityType}
                  >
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

        {result !== null && result.totalCount > 0 && (
          <nav
            aria-label="Audit log pages"
            data-testid="audit-logs-pager"
            className="flex flex-wrap items-center justify-between gap-4 rounded-xl bg-white px-4 py-3 text-sm shadow"
          >
            <p data-testid="audit-logs-caption" className="text-gray-600">
              {`Page ${result.page} of ${result.totalPages} | ${result.totalCount} matching ${
                result.totalCount === 1 ? "entry" : "entries"
              }`}
            </p>
            <div className="flex items-center gap-4">
              {result.page > 1 ? (
                <Link
                  href={pagerHref(Math.max(1, Math.min(result.page - 1, result.totalPages)))}
                  data-testid="audit-logs-previous"
                  className="text-blue-600 hover:underline"
                >
                  Previous
                </Link>
              ) : (
                <span
                  data-testid="audit-logs-previous-disabled"
                  aria-disabled="true"
                  className="text-gray-400"
                >
                  Previous
                </span>
              )}
              {result.page < result.totalPages ? (
                <Link
                  href={pagerHref(result.page + 1)}
                  data-testid="audit-logs-next"
                  className="text-blue-600 hover:underline"
                >
                  Next
                </Link>
              ) : (
                <span
                  data-testid="audit-logs-next-disabled"
                  aria-disabled="true"
                  className="text-gray-400"
                >
                  Next
                </span>
              )}
            </div>
          </nav>
        )}
      </div>
    </main>
  );
}
