"use client";

import { useRef, useState } from "react";
import { Download, FileText, Pencil, Trash2 } from "lucide-react";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type JobCv } from "@/services/vacancies.service";
import { inputClass } from "./fields";
import { day, saveFile } from "./shared";

/** The user's CVs, one file per version. Only he can open them. */
export function CvsView({ cvs, onChanged }: { cvs: JobCv[]; onChanged: () => Promise<unknown> }) {
  const [name, setName] = useState("");
  const [file, setFile] = useState<File | null>(null);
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
    if (next && next !== c.name) void run(() => vacanciesService.renameCv(c.id, next), "Could not rename the CV.");
  }
  function remove(c: JobCv) {
    if (window.confirm(`Delete “${c.name}”? The file cannot be restored.${c.usedIn ? ` ${c.usedIn} application(s) keep its name.` : ""}`)) void run(() => vacanciesService.removeCv(c.id), "Could not delete the CV.");
  }

  return (
    <div className="space-y-3">
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      <form onSubmit={(e) => { e.preventDefault(); void add(); }} className="space-y-3 rounded-xl border border-gray-100 bg-white p-4">
        <p className="text-sm text-gray-600">Keep each version apart, for example “Developer, Hebrew” and “Support, English”, to see later which one was sent. Only you can open the files; employers and assistants do not get them.</p>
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
          <li key={c.id} className="flex items-center gap-3 rounded-xl border border-gray-100 bg-white p-4 text-sm">
            <FileText aria-hidden className="h-5 w-5 shrink-0 text-indigo-500" />
            <span className="min-w-0 flex-1">
              <span dir="auto" className="block break-words font-semibold text-gray-900">{c.name}</span>
              <span className="block break-words text-xs text-gray-600"><bdi>{c.fileName}</bdi> · {Math.max(1, Math.round(c.size / 1024))} KB · added {day(c.createdAt)} · {c.usedIn ? `sent or chosen in ${c.usedIn}` : "not used yet"}</span>
            </span>
            <button onClick={() => vacanciesService.cvFile(c.id).then((b) => saveFile(b, c.fileName)).catch((e) => setError(apiError(e, "Could not download the CV.")))} aria-label={`Download ${c.name}`} title="Download" className="rounded-lg p-2 text-indigo-600 hover:bg-indigo-50"><Download className="h-4 w-4" /></button>
            <button disabled={busy} onClick={() => rename(c)} aria-label={`Rename ${c.name}`} title="Rename" className="rounded-lg p-2 text-gray-500 hover:bg-gray-100"><Pencil className="h-4 w-4" /></button>
            <button disabled={busy} onClick={() => remove(c)} aria-label={`Delete ${c.name}`} title="Delete" className="rounded-lg p-2 text-gray-500 hover:bg-gray-100 hover:text-red-600"><Trash2 className="h-4 w-4" /></button>
          </li>
        ))}
      </ul>
    </div>
  );
}
