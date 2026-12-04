"use client";

import { useState, useEffect } from "react";
import { Menu, Search } from "lucide-react";
import { useAuth } from "@/lib/auth-context";
import { GlobalSearch } from "@/components/layout/GlobalSearch";
import { NotificationsBell } from "@/components/layout/NotificationsBell";
import { HeaderTimer } from "@/components/layout/TimerControl";
import { useSidebar } from "@/components/layout/sidebar-context";

interface HeaderProps {
  title: string;
}

export function Header({ title }: HeaderProps) {
  const { user } = useAuth();
  const [searchOpen, setSearchOpen] = useState(false);
  const { setOpen: openNav } = useSidebar();

  // Ctrl+K / ⌘K shortcut
  useEffect(() => {
    function onKey(e: KeyboardEvent) {
      if ((e.metaKey || e.ctrlKey) && e.key === "k") {
        e.preventDefault();
        setSearchOpen(true);
      }
    }
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, []);

  return (
    <>
      <header className="flex items-center justify-between gap-2 h-16 px-3 sm:px-6 bg-white border-b border-gray-200 shrink-0">
        <div className="flex items-center gap-2 min-w-0">
          <button onClick={() => openNav(true)} aria-label="Open menu"
            className="md:hidden p-2 -ml-1 rounded-lg text-gray-600 hover:bg-gray-100">
            <Menu className="w-5 h-5" />
          </button>
          <h1 className="text-[17px] font-semibold text-gray-900 truncate">{title}</h1>
        </div>

        <div className="flex items-center gap-1 sm:gap-3 shrink-0">
          {/* Search trigger */}
          <button
            onClick={() => setSearchOpen(true)}
            className="hidden md:flex items-center gap-2 px-3 py-1.5 bg-gray-100 rounded-lg text-sm text-gray-500 w-56 cursor-pointer hover:bg-gray-200 transition-colors"
          >
            <Search className="w-4 h-4" />
            <span>Search orders, clients…</span>
            <kbd className="ml-auto text-xs text-gray-400 font-medium">⌘K</kbd>
          </button>

          {/* Mobile search button */}
          <button
            onClick={() => setSearchOpen(true)}
            className="md:hidden p-2 rounded-lg text-gray-500 hover:bg-gray-100 transition-colors"
          >
            <Search className="w-5 h-5" />
          </button>

          {/* Running work timer */}
          <HeaderTimer />

          {/* Reminders */}
          <NotificationsBell />

          {/* Avatar */}
          {user && (
            <div className="hidden sm:flex items-center gap-2.5">
              <div className="w-8 h-8 rounded-full bg-indigo-100 flex items-center justify-center">
                <span className="text-xs font-semibold text-indigo-700">
                  {user.fullName
                    .split(" ")
                    .map((n) => n[0])
                    .join("")
                    .slice(0, 2)
                    .toUpperCase()}
                </span>
              </div>
              <div className="hidden md:block">
                <p className="text-sm font-medium text-gray-900 leading-none">{user.fullName}</p>
                <p className="text-xs text-gray-500 mt-0.5">{user.role}</p>
              </div>
            </div>
          )}
        </div>
      </header>

      {searchOpen && <GlobalSearch open onClose={() => setSearchOpen(false)} />}
    </>
  );
}
