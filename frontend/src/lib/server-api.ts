import { cookies } from "next/headers";

export const apiBaseUrl = process.env.API_URL ?? "http://localhost:5218";

/**
 * Server-side GET against the API using the browser's session cookie.
 * Returns null when there is no session or the API is unreachable.
 */
export async function apiGet(path: string): Promise<Response | null> {
  const cookie = (await cookies()).toString();
  if (!cookie) return null;

  try {
    return await fetch(`${apiBaseUrl}${path}`, {
      headers: { cookie },
      cache: "no-store",
    });
  } catch {
    return null;
  }
}
