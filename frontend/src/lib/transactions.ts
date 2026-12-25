export type TransactionReview = {
  step: string;
  decision: string;
  reviewerUserId: string;
  reviewedAtUtc: string;
};

export type TransactionSummary = {
  id: string;
  subject: string;
  status: string;
  createdByUserId: string;
  departmentId: string | null;
  createdAtUtc: string;
  currentStep: string | null;
  assignedRole: string | null;
  assignedDepartmentId: string | null;
};

export type Transaction = TransactionSummary & {
  body: string;
  reviewHistory: TransactionReview[];
};

export type CreateTransactionInput = {
  subject: string;
  body: string;
};

export class TransactionApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
    this.name = "TransactionApiError";
  }
}

export async function createTransaction(input: CreateTransactionInput): Promise<Transaction> {
  const response = await fetch("/api/transactions", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(input),
  });

  if (!response.ok) {
    const payload = await response.json().catch(() => ({}));
    throw new TransactionApiError(
      payload.message ?? `Request failed (${response.status}).`,
      response.status,
    );
  }

  return (await response.json()) as Transaction;
}

export type ReviewAction = "approve" | "reject";

export async function reviewTransaction(
  id: string,
  action: ReviewAction,
): Promise<Transaction> {
  const response = await fetch(
    `/api/transactions/${encodeURIComponent(id)}/${action}`,
    { method: "POST" },
  );

  if (!response.ok) {
    const payload = await response.json().catch(() => ({}));
    throw new TransactionApiError(
      payload.message ?? `Request failed (${response.status}).`,
      response.status,
    );
  }

  return (await response.json()) as Transaction;
}
