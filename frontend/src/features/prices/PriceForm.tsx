"use client";

import { useState } from "react";
import { FINDING_LABEL } from "@/features/prospects/constants";
import type { ProspectFinding, SaveServiceOffer } from "@/services/prospects.service";
import { hasPrice } from "./shared";

const input = "mt-1 w-full rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-indigo-500";
const label = "block text-xs text-gray-600";
const FINDINGS = Object.keys(FINDING_LABEL) as ProspectFinding[];
type NumberField = "priceFrom" | "priceTo" | "firstPrice" | "monthlyFrom" | "monthlyTo" | "hourlyRate" | "hoursFrom" | "hoursTo" | "days";
const NUMBERS: [NumberField, string][] = [
  ["firstPrice", "First clients"], ["priceFrom", "Usual price, from"], ["priceTo", "Usual price, to"], ["monthlyFrom", "Monthly, from"], ["monthlyTo", "Monthly, to"],
  ["hourlyRate", "Per hour"], ["hoursFrom", "Hours, from"], ["hoursTo", "Hours, to"], ["days", "Working days"],
];

/** Every field of one item. Empty numbers are allowed: they are simply not known yet. */
export function PriceForm({ initial, categories, busy, onSave, onCancel }: {
  initial: SaveServiceOffer; categories: string[]; busy: boolean; onSave: (o: SaveServiceOffer) => void; onCancel: () => void;
}) {
  const [o, setO] = useState(initial);
  const set = (part: Partial<SaveServiceOffer>) => setO((x) => ({ ...x, ...part }));
  const priced = hasPrice(o);
  return (
    <form onSubmit={(e) => { e.preventDefault(); onSave({ ...o, approved: o.approved && priced }); }} className="space-y-3 rounded-xl border border-indigo-200 bg-white p-4">
      <div className="grid gap-3 sm:grid-cols-3">
        <label className={`${label} sm:col-span-2`}>Service *
          <input required maxLength={150} dir="auto" className={input} value={o.name} onChange={(e) => set({ name: e.target.value })} />
        </label>
        <label className={label}>Category
          <input maxLength={60} dir="auto" list="price-categories" className={input} value={o.category ?? ""} onChange={(e) => set({ category: e.target.value })} />
          <datalist id="price-categories">{categories.map((c) => <option key={c} value={c} />)}</datalist>
        </label>
      </div>
      <label className={label}>What is included, and what is not
        <textarea rows={3} maxLength={1000} dir="auto" className={input} value={o.description ?? ""} onChange={(e) => set({ description: e.target.value })} />
      </label>
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-5">
        {NUMBERS.map(([key, text]) => (
          <label key={key} className={label}>{text}
            <input type="number" min={0} step={key === "days" ? 1 : "any"} inputMode="decimal" className={input} value={o[key] ?? ""}
              onChange={(e) => set({ [key]: e.target.value === "" ? null : Number(e.target.value) })} />
          </label>
        ))}
        <label className={label}>Currency
          <select className={input} value={o.currency} onChange={(e) => set({ currency: e.target.value })}>{["ILS", "USD", "EUR"].map((c) => <option key={c}>{c}</option>)}</select>
        </label>
      </div>
      <p className="text-xs text-gray-500">While “First clients” is filled in, meetings and proposals use it. Clear it when you go over to the usual price.</p>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className={label}>Extra costs the client pays
          <textarea rows={2} maxLength={500} dir="auto" className={input} value={o.extras ?? ""} onChange={(e) => set({ extras: e.target.value })} />
        </label>
        <label className={label}>Payment terms
          <textarea rows={2} maxLength={500} dir="auto" className={input} value={o.terms ?? ""} onChange={(e) => set({ terms: e.target.value })} />
        </label>
      </div>
      <fieldset>
        <legend className={label}>Offer it in meetings when the site check finds</legend>
        <div className="mt-1 flex flex-wrap gap-x-4 gap-y-1">
          {FINDINGS.map((f) => (
            <label key={f} className="inline-flex items-center gap-1.5 text-xs text-gray-700">
              <input type="checkbox" checked={o.solves.includes(f)} onChange={(e) => set({ solves: e.target.checked ? [...o.solves, f] : o.solves.filter((x) => x !== f) })} /> {FINDING_LABEL[f]}
            </label>
          ))}
        </div>
      </fieldset>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
        <label className="inline-flex items-center gap-1.5 text-sm text-gray-700"><input type="checkbox" checked={o.approved && priced} disabled={!priced} onChange={(e) => set({ approved: e.target.checked })} /> Approved</label>
        <label className="inline-flex items-center gap-1.5 text-sm text-gray-700"><input type="checkbox" checked={o.isActive} onChange={(e) => set({ isActive: e.target.checked })} /> Offered now</label>
        <span className="flex gap-2">
          <button disabled={busy} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">Save</button>
          <button type="button" onClick={onCancel} className="rounded-lg px-4 py-2 text-sm text-gray-600 hover:bg-gray-100">Cancel</button>
        </span>
      </div>
    </form>
  );
}
