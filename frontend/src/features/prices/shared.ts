import type { SaveServiceOffer, ServiceOffer } from "@/services/prospects.service";

const SIGN: Record<string, string> = { ILS: "₪", USD: "$", EUR: "€" };
const n = (x: number) => x.toLocaleString("en-US");

/** "900–1,200 ₪", "up to 500 ₪", or null when there is neither. */
export function range(from: number | null | undefined, to: number | null | undefined, unit: string): string | null {
  const u = SIGN[unit] ?? unit;
  if (from != null && to != null && from !== to) return `${n(from)}–${n(to)} ${u}`;
  if (from != null) return `${n(from)} ${u}`;
  return to != null ? `up to ${n(to)} ${u}` : null;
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
  Name: "Name", Category: "Category", Description: "Description", PriceFrom: "Usual price, from", PriceTo: "Usual price, to",
  FirstPrice: "First clients", MonthlyFrom: "Monthly, from", MonthlyTo: "Monthly, to", HourlyRate: "Per hour", HoursFrom: "Hours, from", HoursTo: "Hours, to",
  Currency: "Currency", Days: "Working days", Extras: "Extra costs", Terms: "Payment terms", Solves: "Site problems", IsActive: "Offered now", Approved: "Approved",
};
