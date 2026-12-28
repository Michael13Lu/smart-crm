"use client";

import { useEffect, useRef, useState } from "react";
import { Check, Monitor, Moon, Sun } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { useTheme } from "@/lib/theme";

const THEMES = [
  { key: "light", label: msg("Light"), icon: Sun },
  { key: "dark", label: msg("Dark"), icon: Moon },
  { key: "system", label: msg("As on the device"), icon: Monitor },
] as const;

/** The same choice as three buttons in a row: on a phone the header has no room for one more icon. */
export function ThemeRow() {
  useLang();
  const { theme, setTheme } = useTheme();
  return (
    <div role="group" aria-label={tr("Colour theme")} className="flex gap-1 px-1.5 py-1">
      {THEMES.map(({ key, label, icon: Icon }) => (
        <button key={key} type="button" onClick={() => setTheme(key)} aria-pressed={theme === key} aria-label={tr(label)} title={tr(label)}
          className={`flex flex-1 items-center justify-center rounded-lg py-2 ${theme === key ? "bg-indigo-50 text-indigo-700" : "text-gray-600 hover:bg-gray-50"}`}><Icon className="h-4 w-4" /></button>
      ))}
    </div>
  );
}

/** Sun or moon in the corner: what is on now, and the choice. */
export function ThemeMenu() {
  useLang();
  const { theme, dark, setTheme } = useTheme();
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const Now = dark ? Moon : Sun;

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

  return (
    <div ref={ref} className="relative">
      <button type="button" onClick={() => setOpen((o) => !o)} aria-expanded={open} aria-label={tr("Colour theme")} title={tr("Colour theme")}
        className="flex h-8 w-8 items-center justify-center rounded-lg border border-gray-200 bg-white text-gray-600 transition-colors hover:border-indigo-300 hover:text-indigo-700">
        <Now className="h-4 w-4" />
      </button>
      {open && (
        <ul className="absolute end-0 top-full z-50 mt-2 w-52 rounded-xl border border-gray-200 bg-white p-1.5 shadow-lg">
          {THEMES.map(({ key, label, icon: Icon }) => (
            <li key={key}>
              <button type="button" aria-current={theme === key} onClick={() => { setTheme(key); setOpen(false); }}
                className={`flex w-full items-center gap-2.5 rounded-lg px-2 py-2 text-start text-sm ${theme === key ? "bg-indigo-50 text-indigo-700" : "text-gray-700 hover:bg-gray-50"}`}>
                <Icon className="h-4 w-4 shrink-0" /> {tr(label)}
                {theme === key && <Check className="ms-auto h-4 w-4 shrink-0" />}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
