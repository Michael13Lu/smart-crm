"use client";

import { useEffect, useRef, useState } from "react";
import { Bot, Download, FileText, Pencil, Trash2 } from "lucide-react";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type JobCv } from "@/services/vacancies.service";
import { inputClass } from "./fields";
import { day, saveFile } from "./shared";

/** The user's CVs, one file per version. Only he can open them. */
export function CvsView({ cvs, onChanged }: { cvs: JobCv[]; onChanged: () => Promise<unknown> }) {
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
    if (!file || !(await run(() => vacanciesService.addCv(name, file), "Could not save the CV."))) return;
    setName("");
    setFile(null);
    if (picker.current) picker.current.value = "";
  }
  function rename(c: JobCv) {
    const next = window.prompt("Name of the CV", c.name)?.trim();
    if (next && next !== c.name) void run(() => vacanciesService.saveCv(c.id, { name: next }), "Could not rename the CV.");
  }
  function remove(c: JobCv) {
    if (window.confirm(`Delete “${c.name}”? The file cannot be restored.${c.usedIn ? ` ${c.usedIn} application(s) keep its name.` : ""}`)) void run(() => vacanciesService.removeCv(c.id), "Could not delete the CV.");
  }

  return (
    <div className="space-y-3">
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      <form onSubmit={(e) => { e.preventDefault(); void add(); }} className="space-y-3 rounded-xl border border-gray-100 bg-white p-4">
        <p className="text-sm text-gray-600">Keep each version apart, for example “Developer, Hebrew” and “Support, English”, to see later which one was sent. Only you can open the files. Assistants read the text of a CV only when you allow it, to write cover letters from it.</p>
        <div className="grid gap-3 sm:grid-cols-2">
          <label className="block text-xs text-gray-600">Name
            <input dir="auto" required maxLength={100} value={name} placeholder="Developer, Hebrew" onChange={(e) => setName(e.target.value)} className={inputClass} />
          </label>
          <label className="block text-xs text-gray-600">File: PDF or Word, up to 3 MB
            <input ref={picker} type="file" required accept=".pdf,.docx,.doc" onChange={(e) => setFile(e.target.files?.[0] ?? null)} className={inputClass} />
          </label>
        </div>
        <div className="flex justify-end"><button disabled={busy} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">Add the CV</button></div>
      </form>
      {cvs.length === 0 && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">No CVs yet.</p>}
      <ul className="space-y-2">
        {cvs.map((c) => (
          <li key={c.id} className="rounded-xl border border-gray-100 bg-white p-4 text-sm">
           <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
            <FileText aria-hidden className="h-5 w-5 shrink-0 text-indigo-500" />
            <span className="min-w-40 flex-1">
              <span dir="auto" className="block break-words font-semibold text-gray-900">{c.name}</span>
              <span className="block break-words text-xs text-gray-600"><bdi>{c.fileName}</bdi> · {Math.max(1, Math.round(c.size / 1024))} KB · added {day(c.createdAt)} · {c.usedIn ? `sent or chosen in ${c.usedIn}` : "not used yet"}</span>
            </span>
            <button onClick={() => setReading(reading === c.id ? null : c.id)} aria-expanded={reading === c.id} className={`inline-flex items-center gap-1 rounded-lg px-3 py-2 text-xs ${c.forAssistants ? "bg-emerald-50 text-emerald-800" : "border border-gray-200 text-gray-700 hover:bg-gray-50"}`}><Bot className="h-3.5 w-3.5" /> {c.forAssistants ? "Assistants can read it" : "Closed to assistants"}</button>
            <button onClick={() => vacanciesService.cvFile(c.id).then((b) => saveFile(b, c.fileName)).catch((e) => setError(apiError(e, "Could not download the CV.")))} aria-label={`Download ${c.name}`} title="Download" className="rounded-lg p-2 text-indigo-600 hover:bg-indigo-50"><Download className="h-4 w-4" /></button>
            <button disabled={busy} onClick={() => rename(c)} aria-label={`Rename ${c.name}`} title="Rename" className="rounded-lg p-2 text-gray-500 hover:bg-gray-100"><Pencil className="h-4 w-4" /></button>
            <button disabled={busy} onClick={() => remove(c)} aria-label={`Delete ${c.name}`} title="Delete" className="rounded-lg p-2 text-gray-500 hover:bg-gray-100 hover:text-red-600"><Trash2 className="h-4 w-4" /></button>
           </div>
           {reading === c.id && <CvText cv={c} busy={busy} onSave={async (part) => { if (await run(() => vacanciesService.saveCv(c.id, part), "Could not save.")) setReading(null); }} />}
          </li>
        ))}
      </ul>
    </div>
  );
}

/** What assistants would read, and whether they may. */
function CvText({ cv, busy, onSave }: { cv: JobCv; busy: boolean; onSave: (part: { text?: string; forAssistants: boolean }) => void }) {
  const [saved, setSaved] = useState<string | null>(null);
  const [text, setText] = useState("");
  const [error, setError] = useState("");
  useEffect(() => { vacanciesService.cvText(cv.id).then((t) => { setSaved(t); setText(t); }).catch((e) => setError(apiError(e, "Could not read the CV."))); }, [cv.id]);
  if (error) return <p role="alert" className="mt-3 text-sm text-red-700">{error}</p>;
  if (saved === null) return <p className="mt-3 text-xs text-gray-500">Reading…</p>;
  const save = (forAssistants: boolean) => onSave({ ...(text !== saved ? { text } : {}), forAssistants });
  return (
    <div className="mt-3 space-y-2 border-t border-gray-100 pt-3">
      <label className="block text-xs text-gray-600">{saved ? "The text assistants get. Delete here what they should not know." : "The words of this file cannot be read by themselves. Open it, copy all the text and paste it here."}
        <textarea dir="auto" rows={10} maxLength={20000} value={text} onChange={(e) => setText(e.target.value)} className={inputClass} />
      </label>
      <p className="text-xs text-gray-600">Phones and emails are hidden from them automatically. The text goes to the service of the assistant you ask (Claude, ChatGPT, Muse). The file itself does not change.</p>
      <div className="flex flex-wrap justify-end gap-2">
        {cv.forAssistants && <button type="button" disabled={busy} onClick={() => save(false)} className="rounded-lg border border-gray-200 px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 disabled:opacity-60">Close to assistants</button>}
        <button type="button" disabled={busy || !text.trim()} onClick={() => save(true)} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{cv.forAssistants ? "Save" : "Let assistants read it"}</button>
      </div>
    </div>
  );
}
