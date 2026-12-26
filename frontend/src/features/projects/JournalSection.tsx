"use client";

import { useState } from "react";
import {
  ArrowRightLeft, Banknote, GitPullRequestArrow, Hammer, HelpCircle, Loader2, MessageSquare, Phone, Plus,
  StickyNote, Trash2,
} from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { projectsService } from "@/services/projects.service";
import { formatDate, formatHours } from "@/lib/utils";
import { card, input, type Run } from "./ui";
import type { LogEntryType, ProjectDetail as Project } from "@/types";

const LOG_TYPES: Record<LogEntryType, { label: string; icon: typeof Hammer; color: string; manual: boolean }> = {
  WorkReport:    { label: msg("Work done"),      icon: Hammer,              color: "bg-indigo-50 text-indigo-600",  manual: true },
  Meeting:       { label: msg("Call / meeting"), icon: Phone,               color: "bg-sky-50 text-sky-600",        manual: true },
  ClientMessage: { label: msg("Client message"), icon: MessageSquare,       color: "bg-emerald-50 text-emerald-600", manual: true },
  ChangeRequest: { label: msg("Change request"), icon: GitPullRequestArrow, color: "bg-amber-50 text-amber-600",    manual: true },
  Note:          { label: msg("Note"),           icon: StickyNote,          color: "bg-gray-100 text-gray-500",     manual: true },
  StatusChange:  { label: msg("Status"),         icon: ArrowRightLeft,      color: "bg-slate-100 text-slate-500",   manual: false },
  Question:      { label: msg("Question"),       icon: HelpCircle,          color: "bg-amber-50 text-amber-600",    manual: false },
  Payment:       { label: msg("Payment"),        icon: Banknote,            color: "bg-emerald-50 text-emerald-600", manual: false },
};

/** Project history: work done, calls, client messages, scope changes + automatic status/question/payment entries. */
export function JournalSection({ project, busy, canEdit, run }: { project: Project; busy: boolean; canEdit: boolean; run: Run }) {
  useLang();
  const today = new Date().toISOString().split("T")[0];
  const empty = { type: "WorkReport" as LogEntryType, date: today, hours: "", progress: "", summary: "", details: "" };
  const [draft, setDraft] = useState(empty);
  const [open, setOpen] = useState(false);
  const [filter, setFilter] = useState<"all" | "work" | "history">("all");

  const dirty = !!(draft.summary || draft.details || draft.hours);

  async function save(e: React.FormEvent) {
    e.preventDefault();
    if (!draft.summary.trim()) return;
    const ok = await run(() => projectsService.addLogEntry(project.id, {
      type: draft.type,
      date: draft.date ? draft.date + "T12:00:00Z" : undefined,
      summary: draft.summary.trim(),
      details: draft.details.trim() || undefined,
      hours: draft.hours ? parseFloat(draft.hours) : undefined,
      progressPercent: draft.progress ? parseInt(draft.progress, 10) : undefined,
    }), tr("Failed to add the entry. Your text is kept — try again."));
    if (ok) { setDraft({ ...empty, type: draft.type }); setOpen(false); }
  }

  function cancel() {
    if (dirty && !confirm(tr("Discard this unsaved entry?"))) return;
    setOpen(false);
    setDraft(empty);
  }

  const entries = project.logEntries.filter((e) =>
    filter === "all" ? true : filter === "history" ? !LOG_TYPES[e.type]?.manual : LOG_TYPES[e.type]?.manual);

  return (
    <section className={card}>
      <div className="flex flex-wrap items-center justify-between gap-2 px-4 sm:px-6 py-4 border-b border-gray-100">
        <div>
          <h2 className="text-sm font-semibold text-gray-900">{tr("Journal & history")}</h2>
          <p className="text-xs text-gray-400 mt-0.5">{tr("Work done and time spent, calls, client messages, status changes")}</p>
        </div>
        <div className="flex items-center gap-2">
          <select value={filter} onChange={(e) => setFilter(e.target.value as typeof filter)}
            className="px-2 py-1.5 rounded-lg border border-gray-200 text-xs text-gray-600 bg-white">
            <option value="all">{tr("All")}</option>
            <option value="work">{tr("Work & notes")}</option>
            <option value="history">{tr("History")}</option>
          </select>
          {canEdit && !open && (
            <button onClick={() => setOpen(true)}
              className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-medium">
              <Plus className="w-3.5 h-3.5" /> {tr("Add entry")}
            </button>
          )}
        </div>
      </div>

      {open && (
        <form onSubmit={save} className="px-4 sm:px-6 py-4 border-b border-gray-100 bg-gray-50/50 space-y-2">
          <div className="grid grid-cols-2 sm:grid-cols-4 gap-2">
            <select className={input} value={draft.type} onChange={(e) => setDraft({ ...draft, type: e.target.value as LogEntryType })}>
              {Object.entries(LOG_TYPES).filter(([, v]) => v.manual).map(([k, v]) => <option key={k} value={k}>{tr(v.label)}</option>)}
            </select>
            <input className={input} type="date" value={draft.date} onChange={(e) => setDraft({ ...draft, date: e.target.value })} />
            <input className={input} type="number" min="0" step="0.25" placeholder={tr("Hours spent")}
              value={draft.hours} onChange={(e) => setDraft({ ...draft, hours: e.target.value })} />
            <input className={input} type="number" min="0" max="100" step="5" placeholder={tr("Progress % ({progressPercent})", { progressPercent: project.progressPercent })}
              value={draft.progress} onChange={(e) => setDraft({ ...draft, progress: e.target.value })} />
          </div>
          <input className={input} placeholder={tr("What was done / what was agreed")} required
            value={draft.summary} onChange={(e) => setDraft({ ...draft, summary: e.target.value })} />
          <textarea className={`${input} resize-y`} rows={3} placeholder={tr("Details (optional)")}
            value={draft.details} onChange={(e) => setDraft({ ...draft, details: e.target.value })} />
          <div className="flex justify-end gap-2">
            <button type="button" onClick={cancel}
              className="px-3 py-2 rounded-xl text-sm text-gray-600 border border-gray-200 hover:bg-white">{tr("Cancel")}</button>
            <button type="submit" disabled={busy}
              className="flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-60">
              {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Save entry")}
            </button>
          </div>
        </form>
      )}

      {entries.length === 0 ? (
        <p className="px-6 py-8 text-center text-sm text-gray-400">{tr("No entries yet.")}</p>
      ) : (
        <ul className="divide-y divide-gray-50">
          {entries.map((e) => {
            const t = LOG_TYPES[e.type] ?? LOG_TYPES.Note;
            const Icon = t.icon;
            return (
              <li key={e.id} className="group flex gap-3 px-4 sm:px-6 py-3">
                <div className={`w-8 h-8 rounded-lg flex items-center justify-center shrink-0 ${t.color}`}>
                  <Icon className="w-4 h-4" />
                </div>
                <div className="flex-1 min-w-0">
                  <div className="flex flex-wrap items-baseline gap-x-2">
                    <p className={`text-sm ${t.manual ? "font-medium text-gray-900" : "text-gray-600"}`}>{t.manual ? e.summary : trServer(e.summary)}</p>
                    {e.hours > 0 && <span className="text-xs text-indigo-600 font-medium">{formatHours(e.hours)}</span>}
                    {e.progressPercent != null && <span className="text-xs text-gray-400">→ {e.progressPercent}%</span>}
                  </div>
                  {e.details && <p className="text-xs text-gray-500 mt-1 whitespace-pre-wrap">{e.details}</p>}
                  <p className="text-[11px] text-gray-400 mt-1">
                    {tr(t.label)} · {formatDate(e.date)}{e.createdBy ? ` · ${e.createdBy}` : ""}
                  </p>
                </div>
                {canEdit && t.manual && (
                  <button title={tr("Delete entry")}
                    onClick={() => confirm(tr("Delete this journal entry?")) &&
                      run(() => projectsService.deleteLogEntry(project.id, e.id), tr("Failed to delete entry."))}
                    className="sm:opacity-0 sm:group-hover:opacity-100 p-1 h-fit rounded text-gray-300 hover:text-red-600">
                    <Trash2 className="w-3.5 h-3.5" />
                  </button>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
