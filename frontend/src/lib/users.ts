export type UserSummary = {
  id: string;
  email: string;
  fullName: string;
  role: string;
  departmentId: string | null;
  departmentName: string | null;
  isActive: boolean;
};

export type CreateUserInput = {
  email: string;
  fullName: string;
  password: string;
  role: string;
  departmentId: string | null;
};

export type UpdateUserInput = {
  fullName: string;
  role: string;
  departmentId: string | null;
};

export class UserApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
  ) {
    super(message);
    this.name = "UserApiError";
  }
}

async function send(path: string, init: RequestInit): Promise<UserSummary> {
  const response = await fetch(path, init);

  if (!response.ok) {
    const payload = await response.json().catch(() => ({}));
    throw new UserApiError(
      payload.message ?? `Request failed (${response.status}).`,
      response.status,
    );
  }

  return (await response.json()) as UserSummary;
}

export function createUser(input: CreateUserInput): Promise<UserSummary> {
  return send("/api/users", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(input),
  });
}

export function updateUser(id: string, input: UpdateUserInput): Promise<UserSummary> {
  return send(`/api/users/${id}`, {
    method: "PUT",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(input),
  });
}

export function setUserActive(id: string, active: boolean): Promise<UserSummary> {
  return send(`/api/users/${id}/${active ? "activate" : "deactivate"}`, {
    method: "POST",
  });
}
