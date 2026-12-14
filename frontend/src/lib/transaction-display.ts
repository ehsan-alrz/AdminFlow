const dateFormatter = new Intl.DateTimeFormat("en-GB", {
  dateStyle: "medium",
  timeStyle: "short",
});

const statusClasses: Record<string, string> = {
  Submitted: "bg-blue-50 text-blue-700",
  Approved: "bg-green-50 text-green-700",
  Rejected: "bg-red-50 text-red-700",
};

/** Renders an API UTC timestamp in the viewer's local timezone. */
export function formatTransactionDate(createdAtUtc: string): string {
  return dateFormatter.format(new Date(createdAtUtc));
}

/** Badge colors for a transaction status, with a neutral fallback. */
export function transactionStatusClass(status: string): string {
  return statusClasses[status] ?? "bg-gray-100 text-gray-600";
}
