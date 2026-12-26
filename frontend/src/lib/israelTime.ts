import { locale } from "@/lib/i18n";

/**
 * Meeting times are typed and shown in Israel time, whatever the computer's own time zone is.
 * The server converts the typed wall-clock time to UTC (summer time included), so the browser only formats.
 */
const ZONE = "Asia/Jerusalem";

function parts(iso: string) {
  const p = new Intl.DateTimeFormat("en-GB", {
    timeZone: ZONE, year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", hourCycle: "h23",
  }).formatToParts(new Date(iso));
  const get = (t: string) => p.find((x) => x.type === t)?.value ?? "";
  return { y: get("year"), m: get("month"), d: get("day"), h: get("hour"), min: get("minute") };
}

/** A UTC time → the value of a datetime-local field in Israel time ("2026-12-10T10:00"). */
export function toIsraelInput(iso: string): string {
  const { y, m, d, h, min } = parts(iso);
  return `${y}-${m}-${d}T${h}:${min}`;
}

/** "Thu 10 Dec, 10:00" in Israel time. */
export function israelDateTime(iso: string): string {
  return new Intl.DateTimeFormat(locale(), {
    timeZone: ZONE, weekday: "short", day: "numeric", month: "short", hour: "2-digit", minute: "2-digit", hourCycle: "h23",
  }).format(new Date(iso));
}

/** "10 Dec 2026" in Israel time. */
export function israelDate(iso: string): string {
  return new Intl.DateTimeFormat(locale(), { timeZone: ZONE, day: "numeric", month: "short", year: "numeric" }).format(new Date(iso));
}

/** A datetime-local value for a moment some days from now, at the given hour (Israel time). */
export function israelInputInDays(now: number, days: number, hour = 10): string {
  const base = toIsraelInput(new Date(now + days * 86400000).toISOString());
  return `${base.slice(0, 10)}T${String(hour).padStart(2, "0")}:00`;
}
