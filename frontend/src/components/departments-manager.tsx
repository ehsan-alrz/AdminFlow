"use client";

import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import type { Department } from "@/lib/api";

type Props = {
  initial: Department[];
  canManage: boolean;
};

export function DepartmentsManager({ initial, canManage }: Props) {
  const router = useRouter();
  const [departments, setDepartments] = useState<Department[]>(initial);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [name, setName] = useState("");
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  function resetForm() {
    setEditingId(null);
    setName("");
    setCode("");
  }

  function startEdit(department: Department) {
    setEditingId(department.id);
    setName(department.name);
    setCode(department.code);
    setError(null);
  }

  async function request(path: string, method: string, body?: unknown): Promise<Department> {
    const response = await fetch(path, {
      method,
      headers: body ? { "content-type": "application/json" } : undefined,
      body: body ? JSON.stringify(body) : undefined,
    });

    if (response.status === 401) {
      router.push("/login");
      throw new Error("Session expired.");
    }

    if (!response.ok) {
      const payload = await response.json().catch(() => ({}));
      throw new Error(payload.message ?? `Request failed (${response.status}).`);
    }

    return (await response.json()) as Department;
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setError(null);
    setBusy(true);

    try {
      if (editingId) {
        const updated = await request(`/api/departments/${editingId}`, "PUT", { name, code });
        setDepartments((items) => items.map((item) => (item.id === updated.id ? updated : item)));
      } else {
        const created = await request("/api/departments", "POST", { name, code });
        setDepartments((items) =>
          [...items, created].sort((a, b) => a.name.localeCompare(b.name)),
        );
      }
      resetForm();
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Something went wrong.");
    } finally {
      setBusy(false);
    }
  }

  async function toggle(department: Department) {
    setError(null);
    setBusy(true);
    const action = department.isActive ? "deactivate" : "activate";

    try {
      const updated = await request(`/api/departments/${department.id}/${action}`, "POST");
      setDepartments((items) => items.map((item) => (item.id === updated.id ? updated : item)));
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Something went wrong.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-6">
      {canManage && (
        <form onSubmit={onSubmit} className="rounded-xl bg-white p-6 shadow">
          <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-500">
            {editingId ? "Edit department" : "New department"}
          </h2>
          <div className="mt-4 grid gap-3 sm:grid-cols-[2fr_1fr_auto]">
            <input
              required
              maxLength={200}
              placeholder="Name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              className="rounded border border-gray-300 px-3 py-2 text-gray-900"
            />
            <input
              required
              maxLength={20}
              placeholder="Code"
              value={code}
              onChange={(event) => setCode(event.target.value.toUpperCase())}
              className="rounded border border-gray-300 px-3 py-2 font-mono text-gray-900"
            />
            <div className="flex gap-2">
              <button
                type="submit"
                disabled={busy}
                className="rounded bg-blue-600 px-4 py-2 text-white disabled:opacity-60"
              >
                {editingId ? "Save" : "Add"}
              </button>
              {editingId && (
                <button
                  type="button"
                  onClick={resetForm}
                  className="rounded border border-gray-300 px-4 py-2 text-gray-700"
                >
                  Cancel
                </button>
              )}
            </div>
          </div>
        </form>
      )}

      {error && (
        <p role="alert" className="rounded bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </p>
      )}

      <section className="overflow-hidden rounded-xl bg-white shadow">
        <table className="w-full text-left text-sm">
          <thead className="bg-gray-50 text-xs uppercase text-gray-500">
            <tr>
              <th className="px-4 py-3">Code</th>
              <th className="px-4 py-3">Name</th>
              <th className="px-4 py-3">Status</th>
              {canManage && <th className="px-4 py-3 text-right">Actions</th>}
            </tr>
          </thead>
          <tbody>
            {departments.length === 0 && (
              <tr>
                <td
                  colSpan={canManage ? 4 : 3}
                  className="px-4 py-8 text-center text-gray-500"
                >
                  No departments yet.
                </td>
              </tr>
            )}
            {departments.map((department) => (
              <tr key={department.id} className="border-t border-gray-100">
                <td className="px-4 py-3 font-mono text-xs text-gray-700">{department.code}</td>
                <td className="px-4 py-3 text-gray-900">{department.name}</td>
                <td className="px-4 py-3">
                  <span
                    className={
                      department.isActive
                        ? "rounded-full bg-green-50 px-2.5 py-1 text-xs text-green-700"
                        : "rounded-full bg-gray-100 px-2.5 py-1 text-xs text-gray-600"
                    }
                  >
                    {department.isActive ? "Active" : "Inactive"}
                  </span>
                </td>
                {canManage && (
                  <td className="px-4 py-3 text-right">
                    <div className="flex justify-end gap-2">
                      <button
                        type="button"
                        onClick={() => startEdit(department)}
                        disabled={busy}
                        className="rounded border border-gray-300 px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50 disabled:opacity-60"
                      >
                        Edit
                      </button>
                      <button
                        type="button"
                        onClick={() => toggle(department)}
                        disabled={busy}
                        className="rounded border border-gray-300 px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50 disabled:opacity-60"
                      >
                        {department.isActive ? "Deactivate" : "Activate"}
                      </button>
                    </div>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </div>
  );
}
