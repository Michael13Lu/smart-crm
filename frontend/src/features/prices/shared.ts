import { locale, msg, tr, ltr } from "@/lib/i18n";
import type { SaveServiceOffer, ServiceOffer } from "@/services/prospects.service";

const SIGN: Record<string, string> = { ILS: "₪", USD: "$", EUR: "€" };
const n = (x: number) => x.toLocaleString(locale("en-US"));

/** "900–1,200 ₪", "up to 500 ₪", or null when there is neither. */
export function range(from: number | null | undefined, to: number | null | undefined, unit: string): string | null {
  if (unit === "h") return from == null && to == null ? null : tr("{x} h", { x: from != null && to != null && from !== to ? ltr(`${n(from)}–${n(to)}`) : n((from ?? to)!) });
  const u = SIGN[unit] ?? unit;
  if (from != null && to != null && from !== to) return ltr(`${n(from)}–${n(to)} ${u}`);
  if (from != null) return `${n(from)} ${u}`;
  return to != null ? tr("up to {to} {u}", { to: n(to), u }) : null;
}

export const hasPrice = (o: SaveServiceOffer) =>
  [o.priceFrom, o.priceTo, o.firstPrice, o.monthlyFrom, o.monthlyTo, o.hourlyRate].some((x) => x != null);

export const EMPTY: SaveServiceOffer = {
  name: "", category: "", description: "", priceFrom: null, priceTo: null, firstPrice: null, monthlyFrom: null, monthlyTo: null, hourlyRate: null,
  hoursFrom: null, hoursTo: null, currency: "ILS", days: null, extras: "", terms: "", solves: [], isActive: true, approved: false,
};

/** The items under their categories, in the list's own order; those without a category come last. */
export function byCategory(items: ServiceOffer[]): [string, ServiceOffer[]][] {
  const groups = new Map<string, ServiceOffer[]>();
  for (const o of items) {
    const key = o.category ?? "";
    groups.set(key, [...(groups.get(key) ?? []), o]);
  }
  return [...groups].sort(([a], [b]) => Number(a === "") - Number(b === ""));
}

export const FIELD_LABEL: Record<string, string> = {
  Name: msg("Name"), Category: msg("Category"), Description: msg("Description"), PriceFrom: msg("Usual price, from"), PriceTo: msg("Usual price, to"),
  FirstPrice: msg("First clients"), MonthlyFrom: msg("Monthly, from"), MonthlyTo: msg("Monthly, to"), HourlyRate: msg("Per hour"), HoursFrom: msg("Hours, from"), HoursTo: msg("Hours, to"),
  Currency: msg("Currency"), Days: msg("Working days"), Extras: msg("Extra costs"), Terms: msg("Payment terms"), Solves: msg("Site problems"), IsActive: msg("Offered now"), Approved: msg("Approved"),
};
