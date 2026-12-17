"use client";

import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import type { Department } from "@/lib/api";
import {
  createUser,
  updateUser,
  UserApiError,
  type UserSummary,
} from "@/lib/users";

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

function formFor(user: UserSummary | null): FormState {
  if (!user) return emptyForm;

  return {
    email: user.email,
    fullName: user.fullName,
    password: "",
    role: user.role,
    departmentId: user.departmentId ?? "",
  };
}

type UserFormProps = {
  departments: Department[];
  editing: UserSummary | null;
  onSaved: (user: UserSummary) => void;
  onCancelEdit: () => void;
};

export function UserForm({
  departments,
  editing,
  onSaved,
  onCancelEdit,
}: UserFormProps) {
  const router = useRouter();
  const [form, setForm] = useState<FormState>(() => formFor(editing));
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const isEditing = editing !== null;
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
      const departmentId =
        needsDepartment && form.departmentId ? form.departmentId : null;
      const saved = editing
        ? await updateUser(editing.id, {
            fullName: form.fullName,
            role: form.role,
            departmentId,
          })
        : await createUser({
            email: form.email,
            fullName: form.fullName,
            password: form.password,
            role: form.role,
            departmentId,
          });
      if (!editing) {
        setForm(emptyForm);
      }
      onSaved(saved);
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
      <h2
        data-testid="user-form-heading"
        className="text-sm font-semibold uppercase tracking-wide text-gray-500"
      >
        {isEditing ? "Edit user" : "New user"}
      </h2>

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
            readOnly={isEditing}
            autoComplete="off"
            value={form.email}
            onChange={(event) => update("email", event.target.value)}
            className="w-full rounded border border-gray-300 px-3 py-2 text-gray-900 read-only:bg-gray-100 read-only:text-gray-500"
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

        {!isEditing && (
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
        )}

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

      <div className="flex gap-2">
        <button
          type="submit"
          data-testid={isEditing ? "save-user-button" : "create-user-button"}
          disabled={busy}
          className="rounded bg-blue-600 px-4 py-2 text-sm text-white disabled:opacity-60"
        >
          {isEditing
            ? busy
              ? "Saving..."
              : "Save changes"
            : busy
              ? "Creating..."
              : "Create user"}
        </button>
        {isEditing && (
          <button
            type="button"
            data-testid="cancel-edit-button"
            onClick={onCancelEdit}
            disabled={busy}
            className="rounded border border-gray-300 px-4 py-2 text-sm text-gray-700 disabled:opacity-60"
          >
            Cancel
          </button>
        )}
      </div>
    </form>
  );
}
