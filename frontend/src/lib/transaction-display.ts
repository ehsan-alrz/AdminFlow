import type { TransactionReview, TransactionSummary } from "@/lib/transactions";
import { getEffectiveScope } from "@/lib/role-policy";

const dateFormatter = new Intl.DateTimeFormat("en-GB", {
  dateStyle: "medium",
  timeStyle: "short",
});

const statusClasses: Record<string, string> = {
  Submitted: "bg-blue-50 text-blue-700",
  Approved: "bg-green-50 text-green-700",
  Rejected: "bg-red-50 text-red-700",
};

export const DEPARTMENT_MANAGER_STEP = "DepartmentManagerReview";
export const SYSTEM_ADMIN_STEP = "SystemAdminApproval";

const stepLabels: Record<string, string> = {
  [DEPARTMENT_MANAGER_STEP]: "Department manager review",
  [SYSTEM_ADMIN_STEP]: "System admin approval",
};

const roleLabels: Record<string, string> = {
  Employee: "Employee",
  DepartmentManager: "Department manager",
  SystemAdmin: "System admin",
  Auditor: "Auditor",
};

export type WorkflowStepState =
  | "done"
  | "current"
  | "upcoming"
  | "skipped"
  | "unrecorded";

export type WorkflowStepView = {
  step: string;
  label: string;
  state: WorkflowStepState;
  decision: string | null;
};

/** Renders an API UTC timestamp in the viewer's local timezone. */
export function formatTransactionDate(createdAtUtc: string): string {
  return dateFormatter.format(new Date(createdAtUtc));
}

/** Badge colors for a transaction status, with a neutral fallback. */
export function transactionStatusClass(status: string): string {
  return statusClasses[status] ?? "bg-gray-100 text-gray-600";
}

/** Human-readable label for a fixed workflow step. */
export function transactionStepLabel(step: string | null): string {
  if (!step) return "—";
  return stepLabels[step] ?? step;
}

/** Human-readable label for an assigned reviewer role. */
export function assignedRoleLabel(role: string | null): string {
  if (!role) return "—";
  return roleLabels[role] ?? role;
}

/** Formats an API UTC timestamp as `YYYY-MM-DD HH:mm:ss UTC`. */
export function formatWorkflowTimestamp(reviewedAtUtc: string): string {
  const date = new Date(reviewedAtUtc);
  if (Number.isNaN(date.getTime())) return reviewedAtUtc;

  return `${date.toISOString().slice(0, 19).replace("T", " ")} UTC`;
}

/**
 * Projects the fixed workflow into done/current/upcoming/skipped steps for
 * display. The server DTO is authoritative; this only describes what it sent.
 */
export function workflowSteps(
  transaction: Pick<
    TransactionSummary,
    "departmentId" | "status" | "currentStep"
  > & { reviewHistory?: TransactionReview[] },
): WorkflowStepView[] {
  const reviews = transaction.reviewHistory ?? [];
  const relevantSteps =
    transaction.departmentId !== null ||
    reviews.some((review) => review.step === DEPARTMENT_MANAGER_STEP)
      ? [DEPARTMENT_MANAGER_STEP, SYSTEM_ADMIN_STEP]
      : [SYSTEM_ADMIN_STEP];

  return relevantSteps.map((step) => {
    const review = reviews.find((item) => item.step === step);
    if (review) {
      return {
        step,
        label: transactionStepLabel(step),
        state: "done",
        decision: review.decision,
      };
    }

    if (transaction.status === "Submitted" && transaction.currentStep === step) {
      return {
        step,
        label: transactionStepLabel(step),
        state: "current",
        decision: null,
      };
    }

    if (transaction.status === "Submitted") {
      return {
        step,
        label: transactionStepLabel(step),
        state: "upcoming",
        decision: null,
      };
    }

    if (reviews.length === 0) {
      // Terminal rows that predate review history have no recorded step
      // outcomes; do not invent decisions for them.
      return {
        step,
        label: transactionStepLabel(step),
        state: "unrecorded",
        decision: null,
      };
    }

    return {
      step,
      label: transactionStepLabel(step),
      state: "skipped",
      decision: null,
    };
  });
}

/** Current reviewer assignment text, or null when no review is pending. */
export function transactionAssignedReviewerLabel(
  transaction: Pick<
    TransactionSummary,
    "status" | "assignedRole" | "assignedDepartmentId"
  >,
  departmentName: string | null,
): string | null {
  if (transaction.status !== "Submitted" || !transaction.assignedRole) return null;

  const role = assignedRoleLabel(transaction.assignedRole);
  if (
    transaction.assignedRole === "DepartmentManager" &&
    transaction.assignedDepartmentId
  ) {
    return `${role} — ${departmentName ?? "Unknown department"}`;
  }

  return role;
}

/**
 * Mirrors the server's assigned-step rules so review buttons are only rendered
 * for the assigned reviewer. The API stays authoritative on every action.
 */
export function canReviewTransaction(
  transaction: Pick<
    TransactionSummary,
    "status" | "currentStep" | "assignedRole" | "assignedDepartmentId"
  >,
  user: {
    roles: string[];
    departmentId: string | null;
    permissions: string[];
  },
): boolean {
  if (!user.permissions.includes("transactions.approve")) return false;
  if (transaction.status !== "Submitted" || !transaction.currentStep) return false;

  const approveScope = getEffectiveScope(user.roles, "transactions.approve");
  switch (transaction.currentStep) {
    case SYSTEM_ADMIN_STEP:
      return approveScope === "All" && transaction.assignedRole === "SystemAdmin";
    case DEPARTMENT_MANAGER_STEP:
      return (
        approveScope === "Department" &&
        user.departmentId !== null &&
        transaction.assignedRole === "DepartmentManager" &&
        transaction.assignedDepartmentId === user.departmentId
      );
    default:
      return false;
  }
}
