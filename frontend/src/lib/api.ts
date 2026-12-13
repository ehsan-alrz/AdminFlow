export type CurrentUser = {
  id: string;
  email: string;
  fullName: string;
  departmentId: string | null;
  roles: string[];
  permissions: string[];
};

export type Department = {
  id: string;
  name: string;
  code: string;
  isActive: boolean;
};

export async function login(email: string, password: string): Promise<CurrentUser | null> {
  const res = await fetch("/api/auth/login", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "same-origin",
    body: JSON.stringify({ email, password }),
  });

  if (res.status === 401) return null;
  if (!res.ok) throw new Error("Unexpected server error.");
  return res.json();
}

export async function logout(): Promise<void> {
  const res = await fetch("/api/auth/logout", { method: "POST" });
  if (!res.ok) throw new Error("Failed to sign out.");
}
