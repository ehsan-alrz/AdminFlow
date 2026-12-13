import { apiGet } from "@/lib/server-api";
import type { CurrentUser } from "@/lib/api";

/** Server-side session lookup; null when there is no valid session. */
export async function getCurrentUser(): Promise<CurrentUser | null> {
  const response = await apiGet("/api/auth/me");
  if (!response?.ok) return null;

  return (await response.json()) as CurrentUser;
}
