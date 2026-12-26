"use client";

import { useEffect, useRef, useState } from "react";
import { Bot, Download, FileText, Pencil, Trash2 } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type JobCv } from "@/services/vacancies.service";
import { inputClass } from "./fields";
import { day, saveFile } from "./shared";

/** The user's CVs, one file per version. Only he can open them. */
export function CvsView({ cvs, onChanged }: { cvs: JobCv[]; onChanged: () => Promise<unknown> }) {
  useLang();
  const [name, setName] = useState("");
  const [file, setFile] = useState<File | null>(null);
  /** The CV whose text for the assistants is open. */
  const [reading, setReading] = useState<string | null>(null);
  const picker = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function run(action: () => Promise<unknown>, failed: string) {
    setBusy(true);
    setError("");
    try { await action(); await onChanged(); return true; }
    catch (e) { setError(apiError(e, failed)); return false; }
    finally { setBusy(false); }
  }
  async function add() {
    if (!file || !(await run(() => vacanciesService.addCv(name, file), tr("Could not save the CV.")))) return;
    setName("");
    setFile(null);
    if (picker.current) picker.current.value = "";
  }
  function rename(c: JobCv) {
    const next = window.prompt(tr("Name of the CV"), c.name)?.trim();
    if (next && next !== c.name) void run(() => vacanciesService.saveCv(c.id, { name: next }), tr("Could not rename the CV."));
  }
  function remove(c: JobCv) {
    if (window.confirm(tr("Delete “{name}”? The file cannot be restored.{x}", { name: c.name, x: c.usedIn ? ` ${tr("{usedIn} application(s) keep its name.", { usedIn: c.usedIn })}` : "" }))) void run(() => vacanciesService.removeCv(c.id), tr("Could not delete the CV."));
  }

  return (
    <div className="space-y-3">
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      <form onSubmit={(e) => { e.preventDefault(); void add(); }} className="space-y-3 rounded-xl border border-gray-100 bg-white p-4">
        <p className="text-sm text-gray-600">{tr("Keep each version apart, for example “Developer, Hebrew” and “Support, English”, to see later which one was sent. Only you can open the files. Assistants read the text of a CV only when you allow it, to write cover letters from it.")}</p>
        <div className="grid gap-3 sm:grid-cols-2">
          <label className="block text-xs text-gray-600">{tr("Name")}
            <input dir="auto" required maxLength={100} value={name} placeholder={tr("Developer, Hebrew")} onChange={(e) => setName(e.target.value)} className={inputClass} />
          </label>
          <label className="block text-xs text-gray-600">{tr("File: PDF or Word, up to 3 MB")}
            <input ref={picker} type="file" required accept=".pdf,.docx,.doc" onChange={(e) => setFile(e.target.files?.[0] ?? null)} className={inputClass} />
          </label>
        </div>
        <div className="flex justify-end"><button disabled={busy} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Add the CV")}</button></div>
      </form>
      {cvs.length === 0 && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">{tr("No CVs yet.")}</p>}
      <ul className="space-y-2">
        {cvs.map((c) => (
          <li key={c.id} className="rounded-xl border border-gray-100 bg-white p-4 text-sm">
           <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
            <FileText aria-hidden className="h-5 w-5 shrink-0 text-indigo-500" />
            <span className="min-w-40 flex-1">
              <span dir="auto" className="block break-words font-semibold text-gray-900">{c.name}</span>
              <span className="block break-words text-xs text-gray-600"><bdi>{c.fileName}</bdi> {tr("· {kb} KB · added {createdAt} · {x}", { kb: Math.max(1, Math.round(c.size / 1024)), createdAt: day(c.createdAt), x: c.usedIn ? tr("sent or chosen in {usedIn}", { usedIn: c.usedIn }) : tr("not used yet") })}</span>
            </span>
            <button onClick={() => setReading(reading === c.id ? null : c.id)} aria-expanded={reading === c.id} className={`inline-flex items-center gap-1 rounded-lg px-3 py-2 text-xs ${c.forAssistants ? "bg-emerald-50 text-emerald-800" : "border border-gray-200 text-gray-700 hover:bg-gray-50"}`}><Bot className="h-3.5 w-3.5" /> {c.forAssistants ? tr("Assistants can read it") : tr("Closed to assistants")}</button>
            <button onClick={() => vacanciesService.cvFile(c.id).then((b) => saveFile(b, c.fileName)).catch((e) => setError(apiError(e, tr("Could not download the CV."))))} aria-label={tr("Download {name}", { name: c.name })} title={tr("Download")} className="rounded-lg p-2 text-indigo-600 hover:bg-indigo-50"><Download className="h-4 w-4" /></button>
            <button disabled={busy} onClick={() => rename(c)} aria-label={tr("Rename {name}", { name: c.name })} title={tr("Rename")} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100"><Pencil className="h-4 w-4" /></button>
            <button disabled={busy} onClick={() => remove(c)} aria-label={tr("Delete {name}", { name: c.name })} title={tr("Delete")} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100 hover:text-red-600"><Trash2 className="h-4 w-4" /></button>
           </div>
           {reading === c.id && <CvText cv={c} busy={busy} onSave={async (part) => { if (await run(() => vacanciesService.saveCv(c.id, part), tr("Could not save."))) setReading(null); }} />}
          </li>
        ))}
      </ul>
    </div>
  );
}

/** What assistants would read, and whether they may. */
function CvText({ cv, busy, onSave }: { cv: JobCv; busy: boolean; onSave: (part: { text?: string; forAssistants: boolean }) => void }) {
  useLang();
  const [saved, setSaved] = useState<string | null>(null);
  const [text, setText] = useState("");
  const [error, setError] = useState("");
  useEffect(() => { vacanciesService.cvText(cv.id).then((t) => { setSaved(t); setText(t); }).catch((e) => setError(apiError(e, tr("Could not read the CV.")))); }, [cv.id]);
  if (error) return <p role="alert" className="mt-3 text-sm text-red-700">{error}</p>;
  if (saved === null) return <p className="mt-3 text-xs text-gray-500">{tr("Reading…")}</p>;
  const save = (forAssistants: boolean) => onSave({ ...(text !== saved ? { text } : {}), forAssistants });
  return (
    <div className="mt-3 space-y-2 border-t border-gray-100 pt-3">
      <label className="block text-xs text-gray-600">{saved ? tr("The text assistants get. Delete here what they should not know.") : tr("The words of this file cannot be read by themselves. Open it, copy all the text and paste it here.")}
        <textarea dir="auto" rows={10} maxLength={20000} value={text} onChange={(e) => setText(e.target.value)} className={inputClass} />
      </label>
      <p className="text-xs text-gray-600">{tr("Phones and emails are hidden from them automatically. The text goes to the service of the assistant you ask (Claude, ChatGPT, Muse). The file itself does not change.")}</p>
      <div className="flex flex-wrap justify-end gap-2">
        {cv.forAssistants && <button type="button" disabled={busy} onClick={() => save(false)} className="rounded-lg border border-gray-200 px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 disabled:opacity-60">{tr("Close to assistants")}</button>}
        <button type="button" disabled={busy || !text.trim()} onClick={() => save(true)} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{cv.forAssistants ? tr("Save") : tr("Let assistants read it")}</button>
      </div>
    </div>
  );
}
