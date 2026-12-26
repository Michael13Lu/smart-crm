"use client";

import { trServer } from "@/lib/serverText";
import { useState } from "react";
import { X } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import type { CriterionLevel, JobCriteria, JobCriterion, JobSearchSettings, SaveJobProfile, VacancySources } from "@/services/vacancies.service";
import { AddButton, FormButtons, inputClass, LanguagesField, ListField, LongField, NumberField, PickMany, Section, SelectField, TextField } from "./fields";
import { CHANCES, CONTRACTS, CRITERIA, DAYS, EMPLOYMENT, FORMATS, JOB_LEVELS, PERIODS } from "./shared";

const LEVELS: [CriterionLevel, string][] = [["Required", msg("Must match")], ["Preferred", msg("Good to have")], ["Ignore", msg("Does not matter")]];

/** What the user looks for. Every part may stay empty, also the profession: then any job at the right hours fits. */
export function ProfileForm({ initial, sources, busy, onSave, onCancel }: { initial: SaveJobProfile; sources: VacancySources; busy: boolean; onSave: (p: SaveJobProfile) => void; onCancel: () => void }) {
  useLang();
  const [p, setP] = useState(initial);
  const c = p.criteria;
  const set = (part: Partial<JobCriteria>) => setP((x) => ({ ...x, criteria: { ...x.criteria, ...part } }));
  const s = p.search;
  const setSearch = (part: Partial<JobSearchSettings>) => setP((x) => ({ ...x, search: { ...x.search, ...part } }));
  const names = sources.sources.map((x): [string, string] => [x.name, trServer(x.name)]);
  const rule = (k: JobCriterion) => c.rules[k] ?? { level: "Preferred" as const, weight: 1 };
  return (
    <form onSubmit={(e) => { e.preventDefault(); onSave({ ...p, search: { ...s, webQueries: s.webQueries.map((q) => q.trim()).filter(Boolean) } }); }} className="space-y-3 rounded-xl border border-indigo-200 bg-white p-4">
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <TextField wide required name={tr("Name of the profile *")} value={p.name} onChange={(v) => setP((x) => ({ ...x, name: v ?? "" }))} hint={tr("Evening, remote")} />
        <TextField name={tr("I live in")} value={c.country} onChange={(v) => set({ country: v ?? "" })} />
        <TextField required name={tr("My time zone")} value={c.timeZone} onChange={(v) => set({ timeZone: v ?? "" })} />
      </div>
      <Section title={tr("When I am free")} open>
        <div className="space-y-2 sm:col-span-2 lg:col-span-4">
          <p className="text-xs text-gray-600">{tr("An end earlier than the start is on the next day: 17:00–01:00. 00:00–00:00 is the whole day. Leave it empty if the hours do not matter.")}</p>
          {c.free.map((f, i) => {
            const change = (part: Partial<typeof f>) => set({ free: c.free.map((x, j) => (j === i ? { ...x, ...part } : x)) });
            return (
              <div key={i} className="flex flex-wrap items-end gap-2">
                <PickMany name={tr("Days")} value={f.days} options={DAYS} onChange={(days) => change({ days })} />
                <div className="w-28"><TextField type="time" required name={tr("From")} value={f.from} onChange={(v) => change({ from: v ?? "" })} /></div>
                <div className="w-28"><TextField type="time" required name={tr("To")} value={f.to} onChange={(v) => change({ to: v ?? "" })} /></div>
                <button type="button" aria-label={tr("Remove this time")} onClick={() => set({ free: c.free.filter((_, j) => j !== i) })} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100"><X className="h-4 w-4" /></button>
              </div>
            );
          })}
          <AddButton onClick={() => set({ free: [...c.free, { days: [], from: "17:00", to: "23:00" }] })}>{tr("Add time")}</AddButton>
        </div>
        <NumberField name={tr("Hours a week, from")} value={c.hoursMin} onChange={(hoursMin) => set({ hoursMin })} />
        <NumberField name={tr("Hours a week, to")} value={c.hoursMax} onChange={(hoursMax) => set({ hoursMax })} />
      </Section>
      <Section title={tr("What kind of job")} open>
        <ListField name={tr("Professions, separated by commas (empty = any)")} value={c.occupations} onChange={(occupations) => set({ occupations })} hint={tr("support, תמיכה, поддержка")} />
        <ListField name={tr("Skills")} value={c.skills} onChange={(skills) => set({ skills })} />
        <ListField name={tr("Industries")} value={c.industries} onChange={(industries) => set({ industries })} />
        <ListField name={tr("Words that rule a vacancy out")} value={c.excludeWords} onChange={(excludeWords) => set({ excludeWords })} hint={tr("casino, commission only")} />
        <PickMany name={tr("Format")} value={c.formats} options={FORMATS} onChange={(formats) => set({ formats })} />
        <PickMany name={tr("Employment")} value={c.employment} options={EMPLOYMENT} onChange={(employment) => set({ employment })} />
        <PickMany name={tr("Hired as")} value={c.contracts} options={CONTRACTS} onChange={(contracts) => set({ contracts })} />
        <ListField name={tr("Cities, for work on site")} value={c.cities} onChange={(cities) => set({ cities })} />
        <ListField name={tr("Only employers from these countries")} value={c.employerCountries} onChange={(employerCountries) => set({ employerCountries })} />
        <NumberField step="1" name={tr("Not older than, days")} value={c.maxAgeDays} onChange={(maxAgeDays) => set({ maxAgeDays })} />
      </Section>
      <Section title={tr("Pay, languages, experience")} open>
        <NumberField name={tr("Pay, at least")} value={c.salaryMin} onChange={(salaryMin) => set({ salaryMin })} />
        <TextField name={tr("Currency")} value={c.salaryCurrency} onChange={(v) => set({ salaryCurrency: v ?? "" })} />
        <SelectField empty={null} name={tr("Per")} value={c.salaryPer} options={PERIODS} onChange={(v) => set({ salaryPer: v ?? "Hour" })} />
        <NumberField name={tr("My years of experience")} value={c.experienceYears} onChange={(experienceYears) => set({ experienceYears })} />
        <div className="space-y-2 sm:col-span-2 lg:col-span-4">
          <p className="text-xs text-gray-600">{tr("Experience by field: “5 years in sales” is then compared with your years in sales. Name a field in English, with its other names after commas. Add every field you have worked in: any other counts as none.")}</p>
          {c.experience.map((e, i) => {
            const change = (part: Partial<typeof e>) => set({ experience: c.experience.map((x, j) => (j === i ? { ...x, ...part } : x)) });
            return (
              <div key={i} className="flex flex-wrap items-end gap-2">
                <div className="min-w-48 flex-1"><TextField required name={tr("Field")} value={e.field} onChange={(v) => change({ field: v ?? "" })} hint={tr("software development, programming, developer")} /></div>
                <div className="w-24"><NumberField name={tr("Years")} value={e.years} onChange={(years) => change({ years: years ?? 0 })} /></div>
                <button type="button" aria-label={tr("Remove {field}", { field: e.field || tr("this field") })} onClick={() => set({ experience: c.experience.filter((_, j) => j !== i) })} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100"><X className="h-4 w-4" /></button>
              </div>
            );
          })}
          <AddButton onClick={() => set({ experience: [...c.experience, { field: "", years: 1 }] })}>{tr("Add a field")}</AddButton>
        </div>
        <LanguagesField value={c.languages} onChange={(languages) => set({ languages })} />
        <label className="flex items-center gap-2 text-xs text-gray-700 sm:col-span-2"><input type="checkbox" checked={c.hasDegree} onChange={(e) => set({ hasDegree: e.target.checked })} /> {tr("I have a degree")}</label>
        <LongField name={tr("Anything else, for the assistants")} value={c.notes} onChange={(notes) => set({ notes })} />
      </Section>
      <Section title={tr("The short list: Recommended")} open>
        <p className="text-xs text-gray-600 sm:col-span-2 lg:col-span-4">{tr("Vacancies where nothing speaks clearly against you and at least one of these speaks for you. Everything else stays under “All”. Telegram tells only about recommended ones.")}</p>
        <PickMany name={tr("What gives me a chance (none chosen = not needed)")} value={c.chances} options={CHANCES} onChange={(chances) => set({ chances })} />
        <PickMany name={tr("Levels I apply for, by the title (none chosen = any). A title without a level always passes")} value={c.levels} options={JOB_LEVELS} onChange={(levels) => set({ levels })} />
        <label className="flex items-center gap-2 text-xs text-gray-700 sm:col-span-2 lg:col-span-4"><input type="checkbox" checked={c.skipLikelyOnSite} onChange={(e) => set({ skipLikelyOnSite: e.target.checked })} /> {tr("When I do not look for work on site: leave out those that name a city and say nothing about working from home")}</label>
      </Section>
      <Section title={tr("Automatic search")} open>
        <p className="text-xs text-gray-600 sm:col-span-2 lg:col-span-4">{tr("Smart CRM looks at remote job boards and at the job alerts in your mailbox. The boards write in English, so name professions in English too.")}</p>
        <label className="flex items-center gap-2 text-sm text-gray-800 sm:col-span-2 lg:col-span-4"><input type="checkbox" checked={s.auto} onChange={(e) => setSearch({ auto: e.target.checked })} /> {tr("Search by a schedule")}</label>
        {s.auto && <>
          <ListField name={tr("At, in my time zone")} value={s.times} onChange={(times) => setSearch({ times })} hint="08:00, 20:00" />
          <PickMany name={tr("Days (none chosen = every day)")} value={s.days} options={DAYS} onChange={(days) => setSearch({ days })} />
          <label className="flex items-center gap-2 text-xs text-gray-700 sm:col-span-2"><input type="checkbox" checked={s.notify} onChange={(e) => setSearch({ notify: e.target.checked })} /> {tr("Tell me in Telegram about new ones{x}", { x: sources.telegramLinked ? "" : ` ${tr("(link Telegram in Settings first)")}` })}</label>
        </>}
        <label className="flex items-center gap-2 text-xs text-gray-700 sm:col-span-2 lg:col-span-4"><input type="checkbox" checked={s.read} onChange={(e) => setSearch({ read: e.target.checked })} /> {tr("AI reads new vacancies: translates them and finds the hours, pay and languages in the text. Free models; only the vacancy’s text is sent.")}</label>
        <PickMany name={tr("Where (none chosen = everywhere)")} value={s.sources} options={names} onChange={(list) => setSearch({ sources: list })} />
        {sources.webReady && (s.sources.length === 0 || s.sources.includes("Web search")) && (
          <LongField name={tr("Web search: what to look for, one search per line, at most 8. Empty = made of this profile, in Hebrew")} value={s.webQueries.join("\n")} onChange={(v) => setSearch({ webQueries: (v ?? "").split("\n") })} />
        )}
        <label className="flex items-center gap-2 text-xs text-gray-700 sm:col-span-2 lg:col-span-4"><input type="checkbox" checked={s.saveAll} onChange={(e) => setSearch({ saveAll: e.target.checked })} /> {tr("Save everything that is found, also what does not fit: I filter the list myself")}</label>
        <NumberField step="1" name={s.saveAll ? tr("The best new ones to read with AI and to tell about, at most") : tr("New ones in one search, at most")} value={s.maxNew} onChange={(v) => setSearch({ maxNew: v ?? 0 })} />
        {!s.saveAll && <label className="flex items-center gap-2 text-xs text-gray-700 sm:col-span-2"><input type="checkbox" checked={s.includeClarify} onChange={(e) => setSearch({ includeClarify: e.target.checked })} /> {tr("Also save those to clarify. Boards rarely state the hours, so without this little is found.")}</label>}
      </Section>
      <Section title={tr("What matters most")}>
        <p className="text-xs text-gray-600 sm:col-span-2 lg:col-span-4">{tr("“Must match” hides a vacancy that breaks it and asks to clarify one that does not say. The weight, 1–5, counts in the score. What you left empty above is not compared.")}</p>
        {CRITERIA.map(([k, name]) => (
          <div key={k} className="flex items-end gap-1">
            <label className="min-w-0 flex-1 text-xs text-gray-600">{tr(name)}
              <select value={rule(k).level} onChange={(e) => set({ rules: { ...c.rules, [k]: { ...rule(k), level: e.target.value as CriterionLevel } } })} className={inputClass}>
                {LEVELS.map(([v, text]) => <option key={v} value={v}>{tr(text)}</option>)}
              </select>
            </label>
            <select aria-label={tr("Weight: {name}", { name: tr(name) })} disabled={rule(k).level === "Ignore"} value={rule(k).weight} onChange={(e) => set({ rules: { ...c.rules, [k]: { ...rule(k), weight: Number(e.target.value) } } })}
              className="rounded-lg border border-gray-200 bg-white px-2 py-2 text-sm text-gray-900 disabled:opacity-40">{[1, 2, 3, 4, 5].map((n) => <option key={n}>{n}</option>)}</select>
          </div>
        ))}
      </Section>
      <FormButtons busy={busy} onCancel={onCancel} />
    </form>
  );
}
