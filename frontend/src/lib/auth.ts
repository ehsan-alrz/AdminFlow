import { cookies } from "next/headers";
import type { CurrentUser } from "@/lib/api";

const apiBaseUrl = process.env.API_URL ?? "http://localhost:5218";

/**
 * Server-side session lookup. Forwards the browser's identity cookie to the API
 * and returns null when there is no valid session (or the API is unreachable).
 */
export async function getCurrentUser(): Promise<CurrentUser | null> {
  const cookie = (await cookies()).toString();
  if (!cookie) return null;

  try {
    const response = await fetch(`${apiBaseUrl}/api/auth/me`, {
      headers: { cookie },
      cache: "no-store",
    });

    if (!response.ok) return null;

    return (await response.json()) as CurrentUser;
  } catch {
    return null;
  }
}
