import Link from "next/link";
import { notFound, redirect } from "next/navigation";
import { getCurrentUser } from "@/lib/auth";
import { listDepartments } from "@/lib/departments";
import { getTransaction } from "@/lib/server-transactions";
import {
  canReviewTransaction,
  formatTransactionDate,
  formatWorkflowTimestamp,
  transactionAssignedReviewerLabel,
  transactionStatusClass,
  transactionStepLabel,
  workflowSteps,
  type WorkflowStepState,
} from "@/lib/transaction-display";
import { TransactionActions } from "@/components/transaction-actions";

const workflowStepClasses: Record<WorkflowStepState, string> = {
  done: "border-green-200 bg-green-50 text-green-800",
  current: "border-blue-200 bg-blue-50 text-blue-800",
  upcoming: "border-gray-200 bg-white text-gray-500",
  skipped: "border-gray-200 bg-gray-50 text-gray-400",
  unrecorded: "border-gray-200 bg-gray-50 text-gray-500",
};

function workflowStepStateLabel(state: WorkflowStepState, decision: string | null): string {
  if (state === "done") return decision === "Rejected" ? "Rejected" : "Done";
  if (state === "current") return "Current";
  if (state === "upcoming") return "Upcoming";
  if (state === "unrecorded") return "Not recorded";
  return "Not reached";
}

export default async function TransactionDetailPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const user = await getCurrentUser();

  if (!user) {
    redirect("/login");
  }

  const { id } = await params;
  const [transaction, departments] = await Promise.all([getTransaction(id), listDepartments()]);

  if (!transaction) {
    notFound();
  }

  const departmentName = transaction.departmentId
    ? (departments.find((item) => item.id === transaction.departmentId)?.name ?? null)
    : null;
  const department = transaction.departmentId ? (departmentName ?? "Unknown") : "—";

  const requestedBy =
    transaction.createdByUserId === user.id
      ? `${user.fullName} (you)`
      : `User ${transaction.createdByUserId.slice(0, 8)}…`;

  const canReview = canReviewTransaction(transaction, user);
  const steps = workflowSteps(transaction);
  const hasUnrecordedSteps = steps.some((step) => step.state === "unrecorded");
  const assignment = transactionAssignedReviewerLabel(transaction, departmentName);

  return (
    <main className="min-h-screen bg-gray-50 p-6">
      <div className="mx-auto max-w-3xl space-y-6">
        <header className="space-y-1">
          <Link href="/transactions" className="text-sm text-blue-600 hover:underline">
            ← Transactions
          </Link>
          <div className="flex flex-wrap items-center gap-3">
            <h1
              className="text-2xl font-semibold text-gray-900"
              data-testid="transaction-subject"
            >
              {transaction.subject}
            </h1>
            <span
              data-testid="transaction-status"
              className={`rounded-full px-2.5 py-1 text-xs ${transactionStatusClass(
                transaction.status,
              )}`}
            >
              {transaction.status}
            </span>
          </div>
        </header>

        <section className="space-y-4 rounded-xl bg-white p-6 shadow">
          <dl className="grid gap-4 text-sm sm:grid-cols-2">
            <div>
              <dt className="text-xs uppercase text-gray-500">Created</dt>
              <dd className="text-gray-900">
                {formatTransactionDate(transaction.createdAtUtc)}
              </dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Department</dt>
              <dd className="text-gray-900">{department}</dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Requested by</dt>
              <dd className="text-gray-900" title={transaction.createdByUserId}>
                {requestedBy}
              </dd>
            </div>
            <div>
              <dt className="text-xs uppercase text-gray-500">Reference</dt>
              <dd className="font-mono text-xs text-gray-700">{transaction.id}</dd>
            </div>
          </dl>

          <div className="border-t border-gray-100 pt-4">
            <h2 className="text-xs uppercase text-gray-500">Details</h2>
            <p className="mt-2 whitespace-pre-wrap text-gray-900">{transaction.body}</p>
          </div>
        </section>

        <section
          data-testid="workflow-progress"
          className="space-y-4 rounded-xl bg-white p-6 shadow"
        >
          <h2 className="text-xs uppercase text-gray-500">Approval workflow</h2>
          <ol className="space-y-2">
            {steps.map((step, index) => (
              <li
                key={step.step}
                data-testid="workflow-step"
                data-step={step.step}
                data-state={step.state}
                data-decision={step.decision ?? undefined}
                className={`flex items-center gap-3 rounded-lg border px-4 py-3 text-sm ${
                  step.decision === "Rejected"
                    ? "border-red-200 bg-red-50 text-red-800"
                    : workflowStepClasses[step.state]
                }`}
              >
                <span
                  aria-hidden="true"
                  className="flex h-6 w-6 items-center justify-center rounded-full border border-current text-xs font-semibold"
                >
                  {index + 1}
                </span>
                <span className="flex-1 font-medium">{step.label}</span>
                <span className="text-xs uppercase">
                  {workflowStepStateLabel(step.state, step.decision)}
                </span>
              </li>
            ))}
          </ol>
          {hasUnrecordedSteps && (
            <p data-testid="workflow-legacy-note" className="text-sm text-gray-500">
              This transaction completed before step-by-step review history was recorded.
            </p>
          )}
          <p
            data-testid="transaction-assignment"
            data-role={transaction.assignedRole ?? undefined}
            data-department-id={transaction.assignedDepartmentId ?? undefined}
            className="text-sm text-gray-600"
          >
            {assignment
              ? `Assigned to ${assignment}`
              : transaction.status === "Submitted"
                ? "No reviewer assignment is available."
                : "Workflow complete — no reviewer is currently assigned."}
          </p>
        </section>

        <section
          data-testid="review-history"
          className="space-y-4 rounded-xl bg-white p-6 shadow"
        >
          <h2 className="text-xs uppercase text-gray-500">Review history</h2>
          {transaction.reviewHistory.length === 0 ? (
            <p data-testid="review-history-empty" className="text-sm text-gray-500">
              {transaction.status === "Submitted"
                ? "No reviews recorded yet."
                : "No review history was recorded for this transaction."}
            </p>
          ) : (
            <ol className="space-y-3">
              {transaction.reviewHistory.map((review, index) => (
                <li
                  key={`${review.step}-${review.reviewerUserId}-${review.reviewedAtUtc}-${index}`}
                  data-testid="review-history-row"
                  data-step={review.step}
                  data-decision={review.decision}
                  className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border border-gray-100 px-4 py-3 text-sm"
                >
                  <span className="font-medium text-gray-900">
                    {transactionStepLabel(review.step)}
                  </span>
                  <span
                    className={`rounded-full px-2.5 py-0.5 text-xs ${
                      review.decision === "Rejected"
                        ? "bg-red-50 text-red-700"
                        : "bg-green-50 text-green-700"
                    }`}
                  >
                    {review.decision}
                  </span>
                  <span className="text-gray-600" title={review.reviewerUserId}>
                    {review.reviewerUserId === user.id
                      ? "You"
                      : `User ${review.reviewerUserId.slice(0, 8)}…`}
                  </span>
                  <time
                    dateTime={review.reviewedAtUtc}
                    className="ml-auto font-mono text-xs text-gray-500"
                  >
                    {formatWorkflowTimestamp(review.reviewedAtUtc)}
                  </time>
                  {review.comment && (
                    <p
                      data-testid="review-history-comment"
                      className="w-full whitespace-pre-wrap break-words rounded bg-gray-50 px-3 py-2 text-sm text-gray-700"
                    >
                      {review.comment}
                    </p>
                  )}
                </li>
              ))}
            </ol>
          )}
        </section>

        {canReview && <TransactionActions transactionId={transaction.id} />}
      </div>
    </main>
  );
}
