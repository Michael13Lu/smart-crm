"use client";

import { useState, type ReactNode } from "react";
import { Plus, X } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import type { LanguageSkill } from "@/services/vacancies.service";
import { LEVELS } from "./shared";

export const inputClass = "mt-1 w-full rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm text-gray-900 focus:outline-none focus:ring-2 focus:ring-indigo-500";
const labelClass = "block text-xs text-gray-600";

export function Section({ title, open, children }: { title: string; open?: boolean; children: ReactNode }) {
  return (
    <details open={open} className="rounded-lg border border-gray-100 bg-gray-50/60">
      <summary className="cursor-pointer px-3 py-2 text-sm font-medium text-gray-800">{title}</summary>
      <div className="grid gap-3 p-3 pt-1 sm:grid-cols-2 lg:grid-cols-4">{children}</div>
    </details>
  );
}

export function TextField({ name, value, onChange, type = "text", wide, required, hint }: {
  name: string; value?: string | null; onChange: (v: string | null) => void; type?: "text" | "url" | "date" | "time" | "datetime-local"; wide?: boolean; required?: boolean; hint?: string;
}) {
  return (
    <label className={`${labelClass} ${wide ? "sm:col-span-2" : ""}`}>{name}
      <input type={type} required={required} dir="auto" value={value ?? ""} placeholder={hint} onChange={(e) => onChange(e.target.value || null)} className={inputClass} />
    </label>
  );
}

export function LongField({ name, value, onChange, rows = 3 }: { name: string; value?: string | null; onChange: (v: string | null) => void; rows?: number }) {
  return (
    <label className={`${labelClass} sm:col-span-2`}>{name}
      <textarea dir="auto" rows={rows} value={value ?? ""} onChange={(e) => onChange(e.target.value || null)} className={inputClass} />
    </label>
  );
}

export function NumberField({ name, value, onChange, step = "any" }: { name: string; value?: number | null; onChange: (v: number | null) => void; step?: string }) {
  return (
    <label className={labelClass}>{name}
      <input type="number" min={0} step={step} value={value ?? ""} onChange={(e) => onChange(e.target.value === "" ? null : Number(e.target.value))} className={inputClass} />
    </label>
  );
}

export function SelectField<T extends string>({ name, value, options, onChange, empty = msg("Not stated") }: {
  name: string; value?: T | null; options: [T, string][]; onChange: (v: T | null) => void; empty?: string | null;
}) {
  useLang();
  return (
    <label className={labelClass}>{name}
      <select value={value ?? ""} onChange={(e) => onChange((e.target.value || null) as T | null)} className={inputClass}>
        {empty !== null && <option value="">{tr(empty)}</option>}
        {options.map(([k, text]) => <option key={k} value={k}>{tr(text)}</option>)}
      </select>
    </label>
  );
}

/** Yes, no, or not stated: an unknown answer must not look like a "no". */
export const YesNoField = ({ name, value, onChange }: { name: string; value?: boolean | null; onChange: (v: boolean | null) => void }) => (
  <SelectField name={name} value={value == null ? null : value ? "yes" : "no"} options={[["yes", msg("Yes")], ["no", msg("No")]]} onChange={(v) => onChange(v == null ? null : v === "yes")} />
);

export function PickMany<T extends string>({ name, value, options, onChange }: { name: string; value: T[]; options: [T, string][]; onChange: (v: T[]) => void }) {
  useLang();
  return (
    <fieldset className="sm:col-span-2">
      <legend className={labelClass}>{name}</legend>
      <div className="mt-1 flex flex-wrap gap-1">
        {options.map(([k, text]) => (
          <button key={k} type="button" aria-pressed={value.includes(k)} onClick={() => onChange(value.includes(k) ? value.filter((x) => x !== k) : [...value, k])}
            className={`rounded-lg border px-2.5 py-1.5 text-xs ${value.includes(k) ? "border-indigo-600 bg-indigo-600 text-white" : "border-gray-200 bg-white text-gray-700 hover:bg-gray-50"}`}>{tr(text)}</button>
        ))}
      </div>
    </fieldset>
  );
}

/** Several words, one after another separated by commas; read when the field is left. */
export function ListField({ name, value, onChange, hint }: { name: string; value: string[]; onChange: (v: string[]) => void; hint?: string }) {
  const [text, setText] = useState(value.join(", "));
  const read = (s: string) => s.split(/[,\n]/).map((x) => x.trim()).filter(Boolean);
  return (
    <label className={`${labelClass} sm:col-span-2`}>{name}
      <input dir="auto" value={text} placeholder={hint} onChange={(e) => { setText(e.target.value); onChange(read(e.target.value)); }} className={inputClass} />
    </label>
  );
}

export function LanguagesField({ value, onChange }: { value: LanguageSkill[]; onChange: (v: LanguageSkill[]) => void }) {
  useLang();
  const set = (i: number, part: Partial<LanguageSkill>) => onChange(value.map((l, j) => (j === i ? { ...l, ...part } : l)));
  return (
    <div className="space-y-2 sm:col-span-2 lg:col-span-4">
      {value.map((l, i) => (
        <div key={i} className="flex flex-wrap items-end gap-2">
          <div className="min-w-32 flex-1"><TextField name={tr("Language")} value={l.language} onChange={(v) => set(i, { language: v ?? "" })} /></div>
          <div className="min-w-32 flex-1"><SelectField name={tr("Written")} value={l.written} options={LEVELS} onChange={(written) => set(i, { written })} /></div>
          <div className="min-w-32 flex-1"><SelectField name={tr("Spoken")} value={l.spoken} options={LEVELS} onChange={(spoken) => set(i, { spoken })} /></div>
          <button type="button" aria-label={tr("Remove {language}", { language: l.language || tr("language") })} onClick={() => onChange(value.filter((_, j) => j !== i))} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100"><X className="h-4 w-4" /></button>
        </div>
      ))}
      <AddButton onClick={() => onChange([...value, { language: "" }])}>{tr("Add a language")}</AddButton>
    </div>
  );
}

export const AddButton = ({ onClick, children }: { onClick: () => void; children: ReactNode }) => (
  <button type="button" onClick={onClick} className="inline-flex items-center gap-1 rounded-lg border border-gray-200 bg-white px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50"><Plus className="h-3.5 w-3.5" /> {children}</button>
);

export function FormButtons({ busy, onCancel }: { busy: boolean; onCancel: () => void }) {
  useLang();
  return (
    <div className="flex justify-end gap-2">
      <button type="button" onClick={onCancel} className="rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-100">{tr("Cancel")}</button>
      <button disabled={busy} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Save")}</button>
    </div>
  );
}
