import { apiGet } from "@/lib/server-api";
import type { UserSummary } from "@/lib/users";

/** Server-side user list; empty when the session is missing or the API fails. */
export async function listUsers(): Promise<UserSummary[]> {
  const response = await apiGet("/api/users");
  if (!response?.ok) return [];

  return (await response.json()) as UserSummary[];
}
