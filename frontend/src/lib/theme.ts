"use client";

import { useSyncExternalStore } from "react";
import { DARK_QUERY, THEME_COOKIE, type Theme } from "@/lib/theme-script";

/** The choice is in a cookie of the browser, what is shown is <html data-theme>; the colours are in globals.css. */
const listeners = new Set<() => void>();

function saved(): Theme {
  const value = document.cookie.match(new RegExp(`(?:^|; )${THEME_COOKIE}=(light|dark)`))?.[1];
  return (value as Theme | undefined) ?? "system";
}
const isDark = () => document.documentElement.dataset.theme === "dark";

function apply() {
  const theme = saved();
  document.documentElement.dataset.theme = theme === "dark" || (theme === "system" && matchMedia(DARK_QUERY).matches) ? "dark" : "light";
  listeners.forEach((tell) => tell());
}

function subscribe(tell: () => void) {
  // The device may switch by itself in the evening
  if (listeners.size === 0) matchMedia(DARK_QUERY).addEventListener("change", apply);
  listeners.add(tell);
  return () => {
    listeners.delete(tell);
    if (listeners.size === 0) matchMedia(DARK_QUERY).removeEventListener("change", apply);
  };
}

function setTheme(theme: Theme) {
  document.cookie = `${THEME_COOKIE}=${theme}; path=/; max-age=31536000; samesite=lax`;
  apply();
}

export function useTheme() {
  const theme = useSyncExternalStore(subscribe, saved, () => "system" as const);
  const dark = useSyncExternalStore(subscribe, isDark, () => false);
  return { theme, dark, setTheme };
}
