export type UserSummary = {
  id: string;
  email: string;
  fullName: string;
  role: string;
  departmentId: string | null;
  departmentName: string | null;
};

export type CreateUserInput = {
  email: string;
  fullName: string;
  password: string;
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

export async function createUser(input: CreateUserInput): Promise<UserSummary> {
  const response = await fetch("/api/users", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(input),
  });

  if (!response.ok) {
    const payload = await response.json().catch(() => ({}));
    throw new UserApiError(
      payload.message ?? `Request failed (${response.status}).`,
      response.status,
    );
  }

  return (await response.json()) as UserSummary;
}
