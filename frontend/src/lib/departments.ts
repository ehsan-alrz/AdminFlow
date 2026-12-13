import { apiGet } from "@/lib/server-api";
import type { Department } from "@/lib/api";

/** Server-side department list; empty when the session is missing or the API fails. */
export async function listDepartments(): Promise<Department[]> {
  const response = await apiGet("/api/departments");
  if (!response?.ok) return [];

  return (await response.json()) as Department[];
}
