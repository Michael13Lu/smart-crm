"use client";

import { useState, useEffect } from "react";
import { Menu, Search } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { GlobalSearch } from "@/components/layout/GlobalSearch";
import { LanguageMenu } from "@/components/layout/LanguageMenu";
import { NotificationsBell } from "@/components/layout/NotificationsBell";
import { AccountMenu } from "@/components/layout/AccountMenu";
import { HeaderTimer } from "@/components/layout/TimerControl";
import { ThemeMenu } from "@/components/layout/ThemeMenu";
import { useSidebar } from "@/components/layout/sidebar-context";

interface HeaderProps {
  title: string;
}

export function Header({ title }: HeaderProps) {
  useLang();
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
          <button onClick={() => openNav(true)} aria-label={tr("Open menu")}
            className="md:hidden p-2 -ms-1 rounded-lg text-gray-600 hover:bg-gray-100">
            <Menu className="w-5 h-5" />
          </button>
          <h1 className="text-[17px] font-semibold text-gray-900 truncate">{tr(title)}</h1>
        </div>

        <div className="flex items-center gap-1 sm:gap-3 shrink-0">
          {/* Search trigger */}
          <button
            onClick={() => setSearchOpen(true)}
            className="hidden md:flex items-center gap-2 px-3 py-1.5 bg-gray-100 rounded-lg text-sm text-gray-500 w-60 cursor-pointer hover:bg-gray-200 transition-colors"
          >
            <Search className="w-4 h-4 shrink-0" />
            <span className="truncate">{tr("Search orders, clients…")}</span>
            <kbd className="ms-auto text-xs text-gray-400 font-medium">⌘K</kbd>
          </button>

          {/* Mobile search button */}
          <button
            onClick={() => setSearchOpen(true)}
            aria-label={tr("Search")}
            className="md:hidden p-2 rounded-lg text-gray-500 hover:bg-gray-100 transition-colors"
          >
            <Search className="w-5 h-5" />
          </button>

          {/* Running work timer */}
          <HeaderTimer />

          <LanguageMenu />
          {/* On a phone it is in the account menu */}
          <div className="hidden sm:block"><ThemeMenu /></div>

          {/* Reminders and new replies in discussions */}
          <NotificationsBell />

          {/* Account */}
          <AccountMenu />
        </div>
      </header>

      {searchOpen && <GlobalSearch open onClose={() => setSearchOpen(false)} />}
    </>
  );
}
