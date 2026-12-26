"use client";

import { useState } from "react";
import { Pencil, Search, Trash2 } from "lucide-react";
import { vacanciesService, type JobProfile, type SaveJobProfile, type VacancySources } from "@/services/vacancies.service";
import { ProfileForm } from "./ProfileForm";
import { FORMATS, freeTime, label, languages, moment, TEMPLATES } from "./shared";

/** The search profiles: what is looked for. Each vacancy is compared with every profile that is on. */
export function ProfilesView({ profiles, sources, busy, searching, onSearch, run }: { profiles: JobProfile[]; sources: VacancySources; busy: boolean; searching: string | null; onSearch: (id: string) => void; run: (action: () => Promise<unknown>) => Promise<boolean> }) {
  /** A profile's id, or a new one from a template. */
  const [editing, setEditing] = useState<string | SaveJobProfile | null>(null);
  async function save(body: SaveJobProfile, id?: string) {
    if (await run(() => (id ? vacanciesService.updateProfile(id, body) : vacanciesService.createProfile(body)))) setEditing(null);
  }
  return (
    <div className="space-y-3">
      <div className="space-y-2 rounded-xl border border-gray-100 bg-white p-4 text-sm text-gray-600">
        <p>A profile says what job you want and when you are free. You can have several: your profession, any evening job, weekends. Assistants read them before they search.</p>
        <div className="flex flex-wrap items-center gap-1"><span className="text-xs">New profile:</span>
          {TEMPLATES.map((t) => <button key={t.name} onClick={() => setEditing(t)} className="rounded-lg border border-gray-200 bg-white px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50">{t.name || "Empty"}</button>)}
        </div>
      </div>
      {editing && typeof editing === "object" && <ProfileForm key={editing.name} initial={editing} sources={sources} busy={busy} onSave={(b) => save(b)} onCancel={() => setEditing(null)} />}
      {profiles.length === 0 && !editing && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">No profile yet. Start with one of the buttons above.</p>}
      {profiles.map((p) => editing === p.id ? <ProfileForm key={p.id} initial={p} sources={sources} busy={busy} onSave={(b) => save(b, p.id)} onCancel={() => setEditing(null)} /> : (
        <article key={p.id} className="flex flex-wrap items-start gap-x-3 gap-y-2 rounded-xl border border-gray-100 bg-white p-4 text-sm">
          <div className="min-w-48 flex-1 space-y-1">
            <h3 dir="auto" className="break-words font-semibold text-gray-900">{p.name}</h3>
            <p className="break-words text-xs text-gray-600">{summary(p) || "Nothing chosen yet: every vacancy fits."}</p>
            <p className="text-xs text-gray-500">{[p.search.auto ? `Searches ${p.search.days.length ? "on chosen days" : "every day"} at ${p.search.times.join(", ")}` : "Searches only when you press the button", p.lastSearchAt && `last: ${moment(p.lastSearchAt)}`, p.nextSearchAt && `next: ${moment(p.nextSearchAt)}`].filter(Boolean).join(" · ")}</p>
          </div>
          <button disabled={busy || !!searching} onClick={() => onSearch(p.id)} className="inline-flex items-center gap-1 rounded-lg bg-indigo-600 px-3 py-1.5 text-xs text-white hover:bg-indigo-700 disabled:opacity-60"><Search className="h-3.5 w-3.5" /> {searching === p.id ? "Searching…" : "Search now"}</button>
          <label className="flex items-center gap-1.5 pt-1 text-xs text-gray-700"><input type="checkbox" disabled={busy} checked={p.enabled} onChange={(e) => save({ ...p, enabled: e.target.checked }, p.id)} /> On</label>
          <button disabled={busy} onClick={() => setEditing(p.id)} aria-label={`Edit ${p.name}`} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100"><Pencil className="h-4 w-4" /></button>
          <button disabled={busy} aria-label={`Delete ${p.name}`} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100 hover:text-red-600"
            onClick={() => { if (window.confirm(`Delete the profile “${p.name}”? The vacancies stay.`)) void run(() => vacanciesService.removeProfile(p.id)); }}><Trash2 className="h-4 w-4" /></button>
        </article>
      ))}
    </div>
  );
}

function summary({ criteria: c }: JobProfile) {
  return [
    c.free.map(freeTime).join("; "), c.formats.map((f) => label(FORMATS, f)).join(", "), c.occupations.join(", "), c.skills.join(", "),
    c.salaryMin != null && `from ${c.salaryMin} ${c.salaryCurrency}`, c.languages.length > 0 && languages(c.languages),
  ].filter(Boolean).join(" · ");
}
