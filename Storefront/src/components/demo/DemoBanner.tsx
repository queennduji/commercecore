"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useAuth } from "@/components/auth/AuthProvider";

const SOURCE_URL = "https://github.com/queennduji/commercecore";
const linkClass = "font-medium text-foreground underline-offset-4 hover:underline";

export function DemoBanner() {
  const { isDemo, logout } = useAuth();
  const router = useRouter();

  if (!isDemo) {
    return null;
  }

  async function handleExit() {
    await logout();
    router.push("/");
  }

  return (
    <div role="status" className="border-b border-border bg-muted">
      <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-x-6 gap-y-1 px-4 py-2 text-sm sm:px-6">
        <p className="text-muted-foreground">
          <span className="font-medium text-foreground">Read-only demo.</span> Look around freely; changes are turned
          off.
        </p>
        <div className="flex items-center gap-4">
          <Link href="/orders" className={linkClass}>
            Orders
          </Link>
          <Link href="/cart" className={linkClass}>
            Cart
          </Link>
          <a href={SOURCE_URL} target="_blank" rel="noreferrer" className={linkClass}>
            Source code
          </a>
          <button type="button" onClick={handleExit} className={linkClass}>
            Exit demo
          </button>
        </div>
      </div>
    </div>
  );
}
