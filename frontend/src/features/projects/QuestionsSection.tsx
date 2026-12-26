"use client";

import { useState } from "react";
import { Check, CircleSlash, HelpCircle, Loader2, Plus, RotateCcw, Trash2 } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { projectsService } from "@/services/projects.service";
import { formatDate } from "@/lib/utils";
import { card, input, type Run } from "./ui";
import type { ProjectDetail as Project, ProjectQuestion } from "@/types";

const STATUS_STYLE: Record<ProjectQuestion["status"], string> = {
  Open: "bg-amber-50 text-amber-700",
  Answered: "bg-emerald-50 text-emerald-700",
  Dropped: "bg-gray-100 text-gray-500",
};

/** Open questions to the client — the work should not start while any stays open. */
export function QuestionsSection({ project, busy, canEdit, run }: { project: Project; busy: boolean; canEdit: boolean; run: Run }) {
  useLang();
  const [text, setText] = useState("");
  const [answering, setAnswering] = useState<string | null>(null);
  const [answer, setAnswer] = useState("");

  const open = project.questions.filter((q) => q.status === "Open");
  const closed = project.questions.filter((q) => q.status !== "Open");

  async function add(e: React.FormEvent) {
    e.preventDefault();
    if (!text.trim()) return;
    if (await run(() => projectsService.addQuestion(project.id, text.trim()), tr("Failed to add the question. Your text is kept.")))
      setText("");
  }

  async function saveAnswer(q: ProjectQuestion) {
    if (!answer.trim()) return;
    if (await run(() => projectsService.updateQuestion(project.id, q.id, { status: "Answered", answer: answer.trim() }),
      tr("Failed to save the answer. Your text is kept."))) {
      setAnswering(null);
      setAnswer("");
    }
  }

  const item = (q: ProjectQuestion) => (
    <li key={q.id} className="group px-4 sm:px-6 py-3">
      <div className="flex items-start gap-2">
        <span className={`text-[11px] px-2 py-0.5 rounded-full font-medium shrink-0 mt-0.5 ${STATUS_STYLE[q.status]}`}>
          {q.status}
        </span>
        <div className="flex-1 min-w-0">
          <p className={`text-sm ${q.status === "Dropped" ? "text-gray-400 line-through" : "text-gray-900"}`}>{q.text}</p>
          {q.answer && <p className="text-sm text-emerald-800 bg-emerald-50/60 rounded-lg px-2.5 py-1.5 mt-1.5 whitespace-pre-wrap">{q.answer}</p>}
          <p className="text-[11px] text-gray-400 mt-1">
            {tr("Asked {askedAt}{x}", { askedAt: formatDate(q.askedAt), x: q.resolvedAt ? ` · ${tr("closed {resolvedAt}", { resolvedAt: formatDate(q.resolvedAt) })}` : "" })}
          </p>
        </div>
        {canEdit && (
          <div className="flex items-center gap-0.5 shrink-0">
            {q.status === "Open" ? (
              <>
                <button title={tr("Record the answer")} disabled={busy}
                  onClick={() => { setAnswering(q.id); setAnswer(""); }}
                  className="p-1.5 rounded-lg text-gray-400 hover:text-emerald-600 hover:bg-emerald-50"><Check className="w-4 h-4" /></button>
                <button title={tr("Drop — no longer relevant")} disabled={busy}
                  onClick={() => run(() => projectsService.updateQuestion(project.id, q.id, { status: "Dropped" }), tr("Failed to update the question."))}
                  className="p-1.5 rounded-lg text-gray-400 hover:text-gray-700 hover:bg-gray-100"><CircleSlash className="w-4 h-4" /></button>
              </>
            ) : (
              <button title={tr("Reopen")} disabled={busy}
                onClick={() => run(() => projectsService.updateQuestion(project.id, q.id, { status: "Open" }), tr("Failed to reopen the question."))}
                className="p-1.5 rounded-lg text-gray-400 hover:text-amber-600 hover:bg-amber-50"><RotateCcw className="w-4 h-4" /></button>
            )}
            <button title={tr("Delete")} disabled={busy}
              onClick={() => confirm(tr("Delete this question?")) &&
                run(() => projectsService.deleteQuestion(project.id, q.id), tr("Failed to delete the question."))}
              className="sm:opacity-0 sm:group-hover:opacity-100 p-1.5 rounded-lg text-gray-300 hover:text-red-600"><Trash2 className="w-3.5 h-3.5" /></button>
          </div>
        )}
      </div>
      {answering === q.id && (
        <div className="mt-2 ms-0 sm:ms-16 space-y-2">
          <textarea autoFocus className={`${input} resize-y`} rows={2} placeholder={tr("Client's answer")}
            value={answer} onChange={(e) => setAnswer(e.target.value)} />
          <div className="flex justify-end gap-2">
            <button onClick={() => { if (!answer || confirm(tr("Discard the answer?"))) setAnswering(null); }}
              className="px-3 py-1.5 rounded-lg text-xs text-gray-600 border border-gray-200">{tr("Cancel")}</button>
            <button onClick={() => saveAnswer(q)} disabled={busy || !answer.trim()}
              className="flex items-center gap-1 px-3 py-1.5 rounded-lg bg-emerald-600 text-white text-xs font-medium disabled:opacity-50">
              {busy && <Loader2 className="w-3 h-3 animate-spin" />} {tr("Save answer")}
            </button>
          </div>
        </div>
      )}
    </li>
  );

  return (
    <section className={card}>
      <div className="flex items-center justify-between px-4 sm:px-6 py-4 border-b border-gray-100">
        <div>
          <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900">
            <HelpCircle className="w-4 h-4 text-amber-500" /> {tr("Questions to the client")}
            {open.length > 0 && <span className="text-xs font-medium text-amber-700 bg-amber-50 px-2 py-0.5 rounded-full">{tr("{n} open", { n: open.length })}</span>}
          </h2>
          <p className="text-xs text-gray-400 mt-0.5">{tr("Clarify everything before you agree on price and deadline")}</p>
        </div>
      </div>

      {project.questions.length === 0 && <p className="px-6 py-5 text-center text-sm text-gray-400">{tr("No questions yet.")}</p>}
      <ul className="divide-y divide-gray-50">
        {open.map(item)}
        {closed.map(item)}
      </ul>

      {canEdit && (
        <form onSubmit={add} className="flex gap-2 px-4 sm:px-6 py-3 border-t border-gray-100">
          <input className={input} placeholder={tr("e.g. What should happen to the event if the row changes or is deleted?")}
            value={text} onChange={(e) => setText(e.target.value)} />
          <button type="submit" disabled={busy || !text.trim()}
            className="flex items-center gap-1 px-3 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-50 shrink-0">
            <Plus className="w-3.5 h-3.5" /> {tr("Ask")}
          </button>
        </form>
      )}
    </section>
  );
}
