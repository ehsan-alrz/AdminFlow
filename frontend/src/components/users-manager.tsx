"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import type { Department } from "@/lib/api";
import { UserForm } from "@/components/user-form";
import { setUserActive, UserApiError, type UserSummary } from "@/lib/users";

type Props = {
  initial: UserSummary[];
  departments: Department[];
  currentUserId: string;
};

export function UsersManager({ initial, departments, currentUserId }: Props) {
  const router = useRouter();
  const [users, setUsers] = useState(initial);
  const [editing, setEditing] = useState<UserSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busyUserId, setBusyUserId] = useState<string | null>(null);

  function handleSaved(saved: UserSummary) {
    setUsers((items) => {
      const exists = items.some((item) => item.id === saved.id);
      const next = exists
        ? items.map((item) => (item.id === saved.id ? saved : item))
        : [...items, saved];

      return next.sort(
        (left, right) =>
          left.fullName.localeCompare(right.fullName) ||
          left.email.localeCompare(right.email),
      );
    });
    setEditing(null);
    setError(null);
    router.refresh();
  }

  async function toggle(user: UserSummary) {
    setError(null);
    setBusyUserId(user.id);

    try {
      const updated = await setUserActive(user.id, !user.isActive);
      setUsers((items) =>
        items.map((item) => (item.id === updated.id ? updated : item)),
      );
      router.refresh();
    } catch (cause) {
      if (cause instanceof UserApiError && cause.status === 401) {
        router.push("/login");
        return;
      }
      setError(cause instanceof Error ? cause.message : "Something went wrong.");
    } finally {
      setBusyUserId(null);
    }
  }

  return (
    <div className="space-y-6">
      <UserForm
        key={editing?.id ?? "new"}
        departments={departments}
        editing={editing}
        onSaved={handleSaved}
        onCancelEdit={() => setEditing(null)}
      />

      {error && (
        <p role="alert" className="rounded bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </p>
      )}

      <section className="overflow-hidden rounded-xl bg-white shadow">
        <table className="w-full text-left text-sm">
          <thead className="bg-gray-50 text-xs uppercase text-gray-500">
            <tr>
              <th className="px-4 py-3">Name</th>
              <th className="px-4 py-3">Email</th>
              <th className="px-4 py-3">Role</th>
              <th className="px-4 py-3">Department</th>
              <th className="px-4 py-3">Status</th>
              <th className="px-4 py-3 text-right">Actions</th>
            </tr>
          </thead>
          <tbody>
            {users.length === 0 && (
              <tr>
                <td colSpan={6} className="px-4 py-8 text-center text-gray-500">
                  No users yet.
                </td>
              </tr>
            )}
            {users.map((row) => {
              const isSelf = row.id === currentUserId;
              const isBusy = busyUserId === row.id;

              return (
                <tr key={row.id} className="border-t border-gray-100">
                  <td className="px-4 py-3 text-gray-900">{row.fullName}</td>
                  <td className="px-4 py-3 text-gray-700">{row.email}</td>
                  <td className="px-4 py-3">
                    <span className="rounded-full bg-blue-50 px-2.5 py-1 text-xs text-blue-700">
                      {row.role || "No role"}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-gray-700">
                    {row.departmentName ?? "—"}
                  </td>
                  <td className="px-4 py-3">
                    <span
                      data-testid={`user-status-${row.id}`}
                      className={
                        row.isActive
                          ? "rounded-full bg-green-50 px-2.5 py-1 text-xs text-green-700"
                          : "rounded-full bg-gray-100 px-2.5 py-1 text-xs text-gray-600"
                      }
                    >
                      {row.isActive ? "Active" : "Inactive"}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-right">
                    <div className="flex justify-end gap-2">
                      <button
                        type="button"
                        data-testid={`edit-user-${row.id}`}
                        onClick={() => {
                          setEditing(row);
                          setError(null);
                        }}
                        disabled={busyUserId !== null}
                        className="rounded border border-gray-300 px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50 disabled:opacity-60"
                      >
                        Edit
                      </button>
                      <button
                        type="button"
                        data-testid={`toggle-user-${row.id}`}
                        onClick={() => toggle(row)}
                        disabled={busyUserId !== null || isSelf}
                        title={
                          isSelf ? "You cannot deactivate your own account" : undefined
                        }
                        className="rounded border border-gray-300 px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50 disabled:opacity-60"
                      >
                        {isBusy ? "Saving..." : row.isActive ? "Deactivate" : "Activate"}
                      </button>
                    </div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </section>
    </div>
  );
}
