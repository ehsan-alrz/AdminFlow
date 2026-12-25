/**
 * Frontend mirror of the backend RolePolicy matrix. Used only for display
 * gating; the API remains authoritative for every permission check.
 */
export type AccessScope = "Own" | "Department" | "All";

const scopeRank: Record<AccessScope, number> = {
  Own: 1,
  Department: 2,
  All: 3,
};

const roleMatrix: Record<
  string,
  { permissions: readonly string[]; scope: AccessScope }
> = {
  SystemAdmin: {
    permissions: [
      "transactions.read",
      "transactions.create",
      "transactions.approve",
      "users.manage",
      "departments.manage",
      "auditlogs.read",
    ],
    scope: "All",
  },
  DepartmentManager: {
    permissions: [
      "transactions.read",
      "transactions.create",
      "transactions.approve",
    ],
    scope: "Department",
  },
  Employee: {
    permissions: ["transactions.read", "transactions.create"],
    scope: "Own",
  },
  Auditor: {
    permissions: ["transactions.read", "auditlogs.read"],
    scope: "All",
  },
};

/** Widest scope granted by the caller's roles for a permission. */
export function getEffectiveScope(
  roles: readonly string[],
  permission: string,
): AccessScope | null {
  let best: AccessScope | null = null;

  for (const role of roles) {
    const entry = roleMatrix[role];
    if (!entry || !entry.permissions.includes(permission)) continue;
    if (best === null || scopeRank[entry.scope] > scopeRank[best]) {
      best = entry.scope;
    }
  }

  return best;
}
