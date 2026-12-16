"use client";

import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import type { Department } from "@/lib/api";
import { createUser, UserApiError } from "@/lib/users";

const roles = ["Employee", "DepartmentManager", "Auditor", "SystemAdmin"];
const rolesWithDepartment = new Set(["Employee", "DepartmentManager"]);

type FormState = {
  email: string;
  fullName: string;
  password: string;
  role: string;
  departmentId: string;
};

const emptyForm: FormState = {
  email: "",
  fullName: "",
  password: "",
  role: "Employee",
  departmentId: "",
};

export function UserForm({ departments }: { departments: Department[] }) {
  const router = useRouter();
  const [form, setForm] = useState<FormState>(emptyForm);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const needsDepartment = rolesWithDepartment.has(form.role);

  function update<K extends keyof FormState>(key: K, value: FormState[K]) {
    setForm((current) => ({ ...current, [key]: value }));
  }

  function changeRole(role: string) {
    setForm((current) => ({
      ...current,
      role,
      departmentId: rolesWithDepartment.has(role) ? current.departmentId : "",
    }));
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setError(null);
    setBusy(true);

    try {
      await createUser({
        email: form.email,
        fullName: form.fullName,
        password: form.password,
        role: form.role,
        departmentId: needsDepartment && form.departmentId ? form.departmentId : null,
      });
      setForm(emptyForm);
      router.refresh();
    } catch (cause) {
      if (cause instanceof UserApiError && cause.status === 401) {
        router.push("/login");
        return;
      }
      setError(cause instanceof Error ? cause.message : "Something went wrong.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <form
      onSubmit={onSubmit}
      data-testid="user-form"
      className="space-y-4 rounded-xl bg-white p-6 shadow"
    >
      <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-500">New user</h2>

      {error && (
        <p role="alert" className="rounded bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </p>
      )}

      <div className="grid gap-3 sm:grid-cols-2">
        <label className="space-y-1 text-sm text-gray-700">
          <span>Email</span>
          <input
            type="email"
            required
            autoComplete="off"
            value={form.email}
            onChange={(event) => update("email", event.target.value)}
            className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900"
          />
        </label>

        <label className="space-y-1 text-sm text-gray-700">
          <span>Full name</span>
          <input
            required
            maxLength={200}
            value={form.fullName}
            onChange={(event) => update("fullName", event.target.value)}
            className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900"
          />
        </label>

        <label className="space-y-1 text-sm text-gray-700">
          <span>Password</span>
          <input
            type="password"
            required
            minLength={8}
            autoComplete="new-password"
            value={form.password}
            onChange={(event) => update("password", event.target.value)}
            className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900"
          />
          <span className="block text-xs text-gray-500">
            At least 8 characters, with upper, lower, digit and symbol.
          </span>
        </label>

        <label className="space-y-1 text-sm text-gray-700">
          <span>Role</span>
          <select
            value={form.role}
            onChange={(event) => changeRole(event.target.value)}
            className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900"
          >
            {roles.map((role) => (
              <option key={role} value={role}>
                {role}
              </option>
            ))}
          </select>
        </label>

        <label className="space-y-1 text-sm text-gray-700 sm:col-span-2">
          <span>Department</span>
          <select
            value={form.departmentId}
            onChange={(event) => update("departmentId", event.target.value)}
            disabled={!needsDepartment}
            required={needsDepartment}
            className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900 disabled:bg-gray-100 disabled:text-gray-500"
          >
            <option value="">
              {needsDepartment ? "Select a department" : "Not required for this role"}
            </option>
            {departments.map((department) => (
              <option key={department.id} value={department.id}>
                {department.name}
              </option>
            ))}
          </select>
        </label>
      </div>

      <button
        type="submit"
        data-testid="create-user-button"
        disabled={busy}
        className="rounded bg-blue-600 px-4 py-2 text-sm text-white disabled:opacity-60"
      >
        {busy ? "Creating..." : "Create user"}
      </button>
    </form>
  );
}
