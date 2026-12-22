"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { LogoutError, logout } from "@/lib/api";

export function SignOutButton() {
  const router = useRouter();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function onSignOut() {
    setError(null);
    setBusy(true);

    try {
      await logout();
    } catch (cause) {
      if (cause instanceof LogoutError && cause.status === 401) {
        router.replace("/login");
        router.refresh();
        return;
      }

      setError(
        cause instanceof LogoutError
          ? cause.message
          : "Could not sign out. Please try again.",
      );
      setBusy(false);
      return;
    }

    router.replace("/login");
    router.refresh();
  }

  return (
    <div className="flex flex-col items-end gap-2">
      <button
        type="button"
        onClick={onSignOut}
        disabled={busy}
        className="rounded border border-gray-300 bg-white px-4 py-2 text-sm font-medium text-gray-700 hover:bg-gray-100 disabled:opacity-60"
      >
        {busy ? "Signing out..." : "Sign out"}
      </button>
      {error && (
        <p
          role="alert"
          data-testid="sign-out-error"
          className="max-w-xs rounded bg-red-50 px-3 py-2 text-right text-xs text-red-700"
        >
          {error}
        </p>
      )}
    </div>
  );
}
