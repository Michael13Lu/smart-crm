/** Where to go after signing in, when an assistant sent the user to /connect and they had to sign in first. */
const KEY = "afterLogin";
const LIFE_MS = 10 * 60 * 1000;

/** Remembers the current /connect request for ten minutes, in this tab only. */
export function rememberConnect() {
  sessionStorage.setItem(KEY, JSON.stringify({ path: `/connect${window.location.search}`, at: Date.now() }));
}

export function forgetConnect() {
  sessionStorage.removeItem(KEY);
}

export function afterLogin(): string {
  try {
    const saved = JSON.parse(sessionStorage.getItem(KEY) ?? "null") as { path?: string; at?: number } | null;
    if (saved?.path?.startsWith("/connect?") && Date.now() - (saved.at ?? 0) < LIFE_MS) return saved.path;
  } catch { /* nothing usable was saved */ }
  return "/dashboard";
}
