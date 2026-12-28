"use client";

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { LogOut, Settings, UserCog } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { ThemeRow } from "@/components/layout/ThemeMenu";
import { useAuth } from "@/lib/auth-context";

/** Avatar in the header: who is signed in, quick links and sign out. */
export function AccountMenu() {
  useLang();
  const { user, logout, isAdmin } = useAuth();
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;
    function onDown(e: MouseEvent) {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false);
    }
    function onKey(e: KeyboardEvent) { if (e.key === "Escape") setOpen(false); }
    document.addEventListener("mousedown", onDown);
    document.addEventListener("keydown", onKey);
    return () => { document.removeEventListener("mousedown", onDown); document.removeEventListener("keydown", onKey); };
  }, [open]);

  if (!user) return null;

  const initials = user.fullName.split(" ").map((n) => n[0]).join("").slice(0, 2).toUpperCase();

  function signOut() {
    setOpen(false);
    logout();
    router.push("/login");
  }

  const item = "flex items-center gap-2.5 w-full px-3 py-2 rounded-lg text-sm text-gray-700 hover:bg-gray-50";

  return (
    <div ref={ref} className="relative">
      <button onClick={() => setOpen((o) => !o)} aria-label={tr("Account menu")} aria-expanded={open}
        className="flex items-center gap-2.5 p-0.5 md:pe-2 rounded-full md:rounded-xl hover:bg-gray-100 transition-colors">
        <span className="w-8 h-8 rounded-full bg-indigo-100 flex items-center justify-center">
          <span className="text-xs font-semibold text-indigo-700">{initials}</span>
        </span>
        <span className="hidden md:block text-start">
          <span className="block text-sm font-medium text-gray-900 leading-none">{user.fullName}</span>
          <span className="block text-xs text-gray-500 mt-0.5">{tr(user.role)}</span>
        </span>
      </button>

      {open && (
        <div className="absolute end-0 top-full mt-2 z-50 w-64 max-w-[calc(100vw-1.5rem)] bg-white rounded-xl border border-gray-200 shadow-lg p-1.5">
          <div className="px-3 py-2.5 border-b border-gray-100 mb-1">
            <p className="text-sm font-medium text-gray-900 truncate">{user.fullName}</p>
            <p className="text-xs text-gray-500 truncate">{user.email}</p>
            <span className="inline-block mt-1.5 text-[11px] font-medium px-2 py-0.5 rounded-full bg-indigo-50 text-indigo-700">{tr(user.role)}</span>
          </div>
          <div className="mb-1 border-b border-gray-100 pb-1 sm:hidden"><ThemeRow /></div>
          <Link href="/settings" onClick={() => setOpen(false)} className={item}>
            <Settings className="w-4 h-4 text-gray-400" /> {tr("Settings")}
          </Link>
          {isAdmin && (
            <Link href="/users" onClick={() => setOpen(false)} className={item}>
              <UserCog className="w-4 h-4 text-gray-400" /> {tr("Users")}
            </Link>
          )}
          <button onClick={signOut} className={`${item} text-red-600 hover:bg-red-50`}>
            <LogOut className="w-4 h-4" /> {tr("Sign out")}
          </button>
        </div>
      )}
    </div>
  );
}
