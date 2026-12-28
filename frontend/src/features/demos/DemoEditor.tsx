"use client";

import { useState } from "react";
import { ArrowLeft, Loader2, Monitor, Plus, Smartphone, X } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { apiError } from "@/services/projects.service";
import type { SaveDemo } from "@/services/demos.service";
import type { ProspectGroup } from "@/services/prospects.service";
import { DemoPage } from "./DemoPage";
import type { DemoArt, DemoContent } from "./types";

const ART: Record<DemoArt, string> = {
  person: msg("Person"), before_after: msg("Before and after"), tip: msg("Tip"), review: msg("Review"), video: msg("Video"), steps: msg("Three steps"),
};
const input = "w-full rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-indigo-500";
const small = "inline-flex items-center gap-1 rounded-lg border border-dashed border-gray-300 px-2.5 py-1.5 text-xs text-gray-700 hover:bg-gray-50";

/** The page's texts on one side, the page itself, live, on the other. */
export function DemoEditor({ groups, initial, isNew, onSave, onCancel }: {
  groups: ProspectGroup[];
  initial: SaveDemo;
  isNew: boolean;
  onSave: (body: SaveDemo) => Promise<void>;
  onCancel: () => void;
}) {
  useLang();
  const [d, setD] = useState(initial);
  const [wide, setWide] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const c = d.content;
  const set = (part: Partial<DemoContent>) => setD((x) => ({ ...x, content: { ...x.content, ...part } }));
  /** A list with one row changed, or without it. */
  function put<T>(list: T[], i: number, row?: T) { return row === undefined ? list.filter((_, j) => j !== i) : list.map((x, j) => (j === i ? row : x)); }

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      await onSave(d);
    } catch (err) {
      setError(apiError(err, tr("Could not save the demo.")));
      setBusy(false);
    }
  }

  const remove = (label: string, onClick: () => void) => (
    <button type="button" onClick={onClick} aria-label={label} className="shrink-0 self-start rounded-lg p-2 text-gray-400 hover:bg-red-50 hover:text-red-600"><X className="h-4 w-4" /></button>
  );

  return (
    <div className="space-y-4">
      <button onClick={() => { if (d === initial || window.confirm(tr("Leave without saving?"))) onCancel(); }}
        className="inline-flex items-center gap-1 text-sm text-gray-500 hover:text-indigo-600"><ArrowLeft className="rtl:-scale-x-100 h-4 w-4" /> {tr("Demos")}</button>
      <div className="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_minmax(0,1.2fr)]">
        <form onSubmit={submit} className="space-y-5 rounded-xl border border-gray-100 bg-white p-4">
          <div className="grid gap-3 sm:grid-cols-2">
            <Field label={tr("Name (only you see it)")}><input required maxLength={100} dir="auto" value={d.title} onChange={(e) => setD({ ...d, title: e.target.value })} className={input} /></Field>
            <Field label={tr("Group")}>
              <select value={d.groupId ?? ""} onChange={(e) => setD({ ...d, groupId: e.target.value || null })} className={input}>
                <option value="">{tr("Any business")}</option>
                {groups.filter((g) => g.isActive || g.id === d.groupId).map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
              </select>
            </Field>
            <Field label={tr("Address: /demo/…")}><input maxLength={60} pattern="[a-zA-Z0-9]+(-[a-zA-Z0-9]+)*" title={tr("English letters, digits and single hyphens")} placeholder={tr("made up when empty")} value={d.slug} onChange={(e) => setD({ ...d, slug: e.target.value })} className={input} /></Field>
            <Field label={tr("Language")}>
              <select value={c.language} onChange={(e) => set({ language: e.target.value as DemoContent["language"] })} className={input}>
                <option value="he">עברית</option><option value="ru">Русский</option><option value="en">English</option>
              </select>
            </Field>
            <Field label={tr("Color")}>
              <select value={c.accent} onChange={(e) => set({ accent: e.target.value as DemoContent["accent"] })} className={input}>
                <option value="amber">{tr("Amber")}</option><option value="blue">{tr("Blue")}</option><option value="emerald">{tr("Green")}</option><option value="rose">{tr("Rose")}</option><option value="violet">{tr("Violet")}</option>
              </select>
            </Field>
            <Field label={tr("Icon")}>
              <select value={c.icon} onChange={(e) => set({ icon: e.target.value as DemoContent["icon"] })} className={input}>
                <option value="bolt">{tr("Lightning")}</option><option value="wrench">{tr("Wrench")}</option><option value="scissors">{tr("Scissors")}</option><option value="health">{tr("Health")}</option>
                <option value="food">{tr("Food")}</option><option value="home">{tr("Home")}</option><option value="star">{tr("Star")}</option>
              </select>
            </Field>
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <Field label={tr("Business name (invented)")}><input required maxLength={100} dir="auto" value={c.businessName} onChange={(e) => set({ businessName: e.target.value })} className={input} /></Field>
            <Field label={tr("Area")}><input maxLength={100} dir="auto" value={c.area} onChange={(e) => set({ area: e.target.value })} className={input} /></Field>
            <Field label={tr("Phone (invented)")}><input maxLength={100} value={c.phone} onChange={(e) => set({ phone: e.target.value })} className={input} /></Field>
          </div>
          <Field label={tr("Headline")}><input required maxLength={300} dir="auto" value={c.headline} onChange={(e) => set({ headline: e.target.value })} className={input} /></Field>
          <Field label={tr("About")}><textarea rows={3} maxLength={1000} dir="auto" value={c.about} onChange={(e) => set({ about: e.target.value })} className={input} /></Field>

          <fieldset className="space-y-2">
            <legend className="mb-1 text-xs font-medium text-gray-600">{tr("Services")}</legend>
            {c.services.map((s, i) => (
              <div key={i} className="flex gap-1">
                <div className="grid flex-1 gap-1 sm:grid-cols-[2fr_3fr]">
                  <input aria-label={tr("Service {i}", { i: i + 1 })} maxLength={100} dir="auto" value={s.title} onChange={(e) => set({ services: put(c.services, i, { ...s, title: e.target.value }) })} className={input} />
                  <input aria-label={tr("About service {i}", { i: i + 1 })} maxLength={300} dir="auto" value={s.text} onChange={(e) => set({ services: put(c.services, i, { ...s, text: e.target.value }) })} className={input} />
                </div>
                {remove(tr("Remove service {i}", { i: i + 1 }), () => set({ services: put(c.services, i) }))}
              </div>
            ))}
            {c.services.length < 9 && <button type="button" onClick={() => set({ services: [...c.services, { title: "", text: "" }] })} className={small}><Plus className="h-3.5 w-3.5" /> {tr("Service")}</button>}
          </fieldset>

          <fieldset className="space-y-3">
            <legend className="mb-1 text-xs font-medium text-gray-600">{tr("Posts of its social page")}</legend>
            {c.posts.map((p, i) => (
              <div key={i} className="flex gap-1">
                <div className="flex-1 space-y-1">
                  <div className="grid gap-1 sm:grid-cols-2">
                    <input aria-label={tr("Tag of post {i}", { i: i + 1 })} placeholder={tr("Tag")} maxLength={100} dir="auto" value={p.label} onChange={(e) => set({ posts: put(c.posts, i, { ...p, label: e.target.value }) })} className={input} />
                    <select aria-label={tr("Picture of post {i}", { i: i + 1 })} value={p.art} onChange={(e) => set({ posts: put(c.posts, i, { ...p, art: e.target.value as DemoArt }) })} className={input}>
                      {Object.entries(ART).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
                    </select>
                  </div>
                  <textarea aria-label={tr("Text of post {i}", { i: i + 1 })} rows={3} maxLength={1000} dir="auto" value={p.text} onChange={(e) => set({ posts: put(c.posts, i, { ...p, text: e.target.value }) })} className={input} />
                </div>
                {remove(tr("Remove post {i}", { i: i + 1 }), () => set({ posts: put(c.posts, i) }))}
              </div>
            ))}
            {c.posts.length < 12 && <button type="button" onClick={() => set({ posts: [...c.posts, { label: "", text: "", art: "tip" }] })} className={small}><Plus className="h-3.5 w-3.5" /> {tr("Post")}</button>}
          </fieldset>

          <fieldset className="space-y-2">
            <legend className="mb-1 text-xs font-medium text-gray-600">{tr("How it works, step by step")}</legend>
            {c.steps.map((s, i) => (
              <div key={i} className="flex gap-1">
                <input aria-label={tr("Step {i}", { i: i + 1 })} maxLength={300} dir="auto" value={s} onChange={(e) => set({ steps: put(c.steps, i, e.target.value) })} className={input} />
                {remove(tr("Remove step {i}", { i: i + 1 }), () => set({ steps: put(c.steps, i) }))}
              </div>
            ))}
            {c.steps.length < 5 && <button type="button" onClick={() => set({ steps: [...c.steps, ""] })} className={small}><Plus className="h-3.5 w-3.5" /> {tr("Step")}</button>}
          </fieldset>

          <div className="sticky -bottom-3 -mx-4 -mb-4 flex sm:-bottom-6 flex-wrap items-center gap-3 rounded-b-xl border-t border-gray-100 bg-white p-4">
            <label className="flex items-center gap-2 text-sm text-gray-700">
              <input type="checkbox" checked={d.isPublished} onChange={(e) => setD({ ...d, isPublished: e.target.checked })} /> {tr("Published: opens by its link")}
            </label>
            <button type="submit" disabled={busy} className="ms-auto inline-flex items-center gap-1.5 rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">
              {busy && <Loader2 className="h-4 w-4 animate-spin" />} {isNew ? tr("Add demo") : tr("Save")}
            </button>
            {error && <p className="w-full text-sm text-red-700">{error}</p>}
          </div>
        </form>

        <div className="space-y-2 xl:sticky xl:top-0">
          <div className="flex gap-1">
            {([[false, tr("Phone"), Smartphone], [true, tr("Computer"), Monitor]] as const).map(([w, name, Icon]) => (
              <button key={name} type="button" onClick={() => setWide(w)} aria-pressed={wide === w}
                className={`inline-flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs ${wide === w ? "bg-gray-900 text-surface" : "bg-white text-gray-700 hover:bg-gray-100"}`}><Icon className="h-3.5 w-3.5" /> {name}</button>
            ))}
          </div>
          <div className={`mx-auto h-[75vh] overflow-y-auto overflow-x-hidden border border-gray-300 bg-white shadow-lg ${wide ? "rounded-xl" : "max-w-[390px] rounded-[2rem]"}`}>
            <div style={wide ? { zoom: 0.5 } : undefined}><DemoPage content={c} /></div>
          </div>
        </div>
      </div>
    </div>
  );
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return <label className="block"><span className="mb-1 block text-xs font-medium text-gray-600">{label}</span>{children}</label>;
}
