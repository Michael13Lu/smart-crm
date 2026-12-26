"use client";

import { trServer } from "@/lib/serverText";
import { SlidersHorizontal } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import type { FitGroup, VacancyFilter, VacancyPage } from "@/services/vacancies.service";
import { inputClass, NumberField, PickMany, SelectField } from "./fields";
import { EMPLOYMENT, FIT, FORMATS, PERIODS } from "./shared";

export const EMPTY_FILTER: VacancyFilter = {
  words: "", sources: [], formats: [], employment: [], groups: [], recommended: false, city: "", days: null, payFrom: null, currency: "ILS", per: "Month", experienceMax: null,
  myHours: false, myLanguages: false, myCountry: false, unstated: true, sort: "Newest",
};
const KEY = "find-job-filter";

/** What opens first: the short list, the best at the top. */
const FIRST: VacancyFilter = { ...EMPTY_FILTER, recommended: true, sort: "BestFit" };
/** The filter stays in this browser. A part added later, or a broken record, takes the empty value. */
export function savedFilter(): VacancyFilter {
  try {
    const saved = JSON.parse(localStorage.getItem(KEY) ?? "{}");
    // Saved before there was a short list
    return "recommended" in saved ? { ...EMPTY_FILTER, ...saved } : { ...FIRST, ...saved, recommended: true, sort: "BestFit" };
  } catch { return FIRST; }
}
export function saveFilter(f: VacancyFilter) {
  try { localStorage.setItem(KEY, JSON.stringify(f)); } catch { /* a private window: only not remembered */ }
}
/** How many things are chosen, without the words and the order. */
export const chosen = (f: VacancyFilter) =>
  [f.sources.length, f.formats.length, f.employment.length, f.groups.length, f.city, f.days, f.payFrom != null, f.experienceMax != null, f.myHours, f.myLanguages, f.myCountry, !f.unstated].filter(Boolean).length;

const DAYS: [string, string][] = [["0", msg("Today")], ["1", msg("Since yesterday")], ["3", msg("Last 3 days")], ["7", msg("Last week")], ["14", msg("Last 2 weeks")]];
const CURRENCIES: [string, string][] = [["ILS", "₪"], ["USD", "$"], ["EUR", "€"]];
const KEEP: [string, string][] = [["7", msg("7 days")], ["14", msg("14 days")], ["30", msg("30 days")], ["60", msg("60 days")], ["90", msg("90 days")], ["0", msg("Never")]];

/** What to show, as on a job board. Everything that was found is in the list until the user filters it. */
export function FilterPanel({ filter, page, country, busy, onChange, onKeepDays }: { filter: VacancyFilter; page: VacancyPage; country?: string; busy: boolean; onChange: (f: VacancyFilter) => void; onKeepDays: (days: number) => void }) {
  useLang();
  const set = (part: Partial<VacancyFilter>) => onChange({ ...filter, ...part });
  const count = chosen(filter);
  const names = [...new Set([...page.sources.map((s) => s.name), ...filter.sources])];
  const keep = String(page.keepDays);
  const check = (key: "myHours" | "myLanguages" | "myCountry" | "unstated", text: string) => (
    <label className="flex items-center gap-2 text-xs text-gray-700"><input type="checkbox" checked={filter[key]} onChange={(e) => set({ [key]: e.target.checked })} /> {text}</label>
  );
  return (
    <details className="rounded-xl border border-gray-100 bg-white">
      <summary className="cursor-pointer px-4 py-3 text-sm font-medium text-gray-900"><SlidersHorizontal aria-hidden className="me-1.5 inline h-4 w-4 text-indigo-500" />{tr("Filters{x}", { x: count > 0 ? ` (${count})` : "" })}</summary>
      <div className="grid gap-3 border-t border-gray-100 p-4 sm:grid-cols-2 lg:grid-cols-4">
        <PickMany name={tr("Site")} value={filter.sources} options={names.map((n) => [n, `${trServer(n)} (${page.sources.find((s) => s.name === n)?.count ?? 0})`])} onChange={(sources) => set({ sources })} />
        {country !== undefined && <PickMany name={tr("Compared with my profile")} value={filter.groups} options={(Object.keys(FIT) as FitGroup[]).map((g) => [g, `${tr(FIT[g].label)} (${page.groups[g] ?? 0})`])} onChange={(groups) => set({ groups })} />}
        <PickMany name={tr("Where to work")} value={filter.formats} options={FORMATS} onChange={(formats) => set({ formats })} />
        <PickMany name={tr("Employment")} value={filter.employment} options={EMPLOYMENT} onChange={(employment) => set({ employment })} />
        <SelectField name={tr("Published")} empty={tr("Any time")} value={filter.days == null ? null : String(filter.days)} options={DAYS} onChange={(v) => set({ days: v == null ? null : Number(v) })} />
        <label className="block text-xs text-gray-600">{tr("City")}
          <input dir="auto" list="vacancy-cities" value={filter.city} onChange={(e) => set({ city: e.target.value })} className={inputClass} />
          <datalist id="vacancy-cities">{page.cities.map((c) => <option key={c} value={c} />)}</datalist>
        </label>
        <div className="flex items-end gap-1 sm:col-span-2">
          <div className="min-w-0 flex-1"><NumberField name={tr("Pay, from")} value={filter.payFrom} onChange={(payFrom) => set({ payFrom })} /></div>
          <select aria-label={tr("Currency")} value={filter.currency} onChange={(e) => set({ currency: e.target.value })} className="rounded-lg border border-gray-200 bg-white px-2 py-2 text-sm text-gray-900">{CURRENCIES.map(([k, t]) => <option key={k} value={k}>{t}</option>)}</select>
          <select aria-label={tr("Pay per")} value={filter.per} onChange={(e) => set({ per: e.target.value as VacancyFilter["per"] })} className="rounded-lg border border-gray-200 bg-white px-2 py-2 text-sm text-gray-900">{PERIODS.map(([k, t]) => <option key={k} value={k}>{tr(t)}</option>)}</select>
        </div>
        <NumberField name={tr("Experience asked, up to, years")} value={filter.experienceMax} onChange={(experienceMax) => set({ experienceMax })} />
        <div className="space-y-2">
          {country !== undefined && <>
            {check("myHours", tr("The hours fit my free time"))}
            {check("myLanguages", tr("I know the languages"))}
            {country && check("myCountry", tr("Open to people in {country}", { country: tr(country) }))}
          </>}
        </div>
        <div className="space-y-2 sm:col-span-2">
          {check("unstated", tr("Also show vacancies that do not say"))}
          <p className="text-xs text-gray-500">{tr("Many do not state the hours, the pay or the place. Turned off, only those that say it and match are left.")}</p>
        </div>
        <div className="flex flex-wrap items-end justify-between gap-3 border-t border-gray-100 pt-3 sm:col-span-2 lg:col-span-4">
          <label className="text-xs text-gray-600">{tr("Delete vacancies I did not touch after")}
            <select disabled={busy} value={keep} onChange={(e) => onKeepDays(Number(e.target.value))} className={inputClass}>
              {(KEEP.some(([k]) => k === keep) ? KEEP : [...KEEP, [keep, tr("{n} day|{n} days", { n: Number(keep) })]]).map(([k, t]) => <option key={k} value={k}>{tr(t)}</option>)}
            </select>
          </label>
          <button type="button" disabled={count === 0} onClick={() => onChange({ ...EMPTY_FILTER, words: filter.words, sort: filter.sort, recommended: filter.recommended })} className="rounded-lg border border-gray-200 px-3 py-2 text-xs text-gray-700 hover:bg-gray-50 disabled:opacity-50">{tr("Clear the filters")}</button>
        </div>
      </div>
    </details>
  );
}
