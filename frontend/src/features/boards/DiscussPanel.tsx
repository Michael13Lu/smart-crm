"use client";

import { useEffect, useRef, useState } from "react";
import { Check, Copy, Loader2, NotebookPen, RotateCcw, Send, X } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { boardsService, type ChatTurn } from "@/services/boards.service";
import { notesService } from "@/services/notes.service";
import { apiError } from "@/services/projects.service";
import { Markdown, plainText } from "./Markdown";

/** Questions a beginner consultant asks most; the answer comes in the question's language. */
const QUICK = [
  msg("What did I miss on this diagram?"),
  msg("What questions to ask the owner?"),
  msg("Where does the business lose clients or money?"),
  msg("Suggest simple solutions"),
];

interface Turn extends ChatTurn {
  /** The selection the question was about (user turns). */
  selection?: string;
  model?: string;
  fallback?: string;
  saved?: boolean;
}

interface Props {
  boardId: string;
  boardTitle: string;
  /** The selected blocks and arrows as text; empty = the whole board. */
  selection: string;
  prospectId: string | null;
  topic: string | null;
  onClose: () => void;
}

/**
 * A conversation with the user's language model (free Groq by default, Settings → "Check the order") about the
 * selected part of the board. Kept only on this page: an answer worth keeping is saved as a note with one click.
 */
export function DiscussPanel({ boardId, boardTitle, selection, prospectId, topic, onClose }: Props) {
  useLang();
  const [turns, setTurns] = useState<Turn[]>([]);
  const [question, setQuestion] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [copied, setCopied] = useState<number | null>(null);
  const end = useRef<HTMLDivElement>(null);

  useEffect(() => { end.current?.scrollIntoView({ behavior: "smooth", block: "end" }); }, [turns.length, busy]);

  async function ask(q: string) {
    const text = q.trim();
    if (!text || busy) return;
    setBusy(true);
    setError("");
    const history: ChatTurn[] = turns.map(({ role, text: t, selection: s }) => ({
      role, text: role === "user" && s ? `Selected on the board:\n${s}\n\nMy question: ${t}` : t,
    }));
    setTurns((ts) => [...ts, { role: "user", text, selection: selection || undefined }]);
    setQuestion("");
    try {
      const a = await boardsService.discuss(boardId, { selection, question: text, history });
      setTurns((ts) => [...ts, {
        role: "assistant", text: a.answer, model: a.model,
        fallback: a.fallbackFrom ? tr("{fallbackFrom} did not answer ({fallbackReason})", { fallbackFrom: a.fallbackFrom, fallbackReason: a.fallbackReason }) : undefined,
      }]);
    } catch (e) {
      setError(apiError(e, tr("The model did not answer.")));
      setTurns((ts) => ts.slice(0, -1));
      setQuestion(text);
    } finally {
      setBusy(false);
    }
  }

  async function saveAsNote(i: number) {
    const answer = turns[i];
    const asked = turns[i - 1];
    const text = [
      `💬 «${boardTitle}»${asked?.selection ? `\n${tr("Selected")}:\n${asked.selection}` : ""}`,
      asked ? `\n${tr("Question")}: ${asked.text}` : "",
      `\n${tr("Answer")} (${answer.model ?? "model"}):\n${plainText(answer.text)}`,
    ].join("").slice(0, 10000);
    try {
      await notesService.create({ text, prospectId, topic: prospectId ? null : topic });
      setTurns((ts) => ts.map((t, n) => (n === i ? { ...t, saved: true } : t)));
    } catch (e) {
      setError(apiError(e, tr("Could not save the note.")));
    }
  }

  async function copy(i: number) {
    await navigator.clipboard.writeText(turns[i].text);
    setCopied(i);
    setTimeout(() => setCopied(null), 1500);
  }

  return (
    <aside className="w-full max-w-[24rem] sm:w-96 shrink-0 border-s border-gray-100 bg-white flex flex-col min-h-0 absolute inset-y-0 end-0 z-10 sm:static shadow-lg sm:shadow-none">
      <div className="flex items-center gap-2 px-3 py-2 border-b border-gray-100">
        <h2 className="text-sm font-semibold text-gray-900">{tr("Discuss")}</h2>
        {turns.length > 0 && (
          <button onClick={() => { setTurns([]); setError(""); }} className="text-xs text-gray-500 hover:text-indigo-700 inline-flex items-center gap-0.5" title={tr("Start a new conversation")}>
            <RotateCcw className="w-3 h-3" /> {tr("New")}
          </button>
        )}
        <button onClick={onClose} className="ms-auto p-1 rounded text-gray-400 hover:bg-gray-100" aria-label={tr("Close")}><X className="w-4 h-4" /></button>
      </div>

      <div className="flex-1 min-h-0 overflow-y-auto px-3 py-3 space-y-3 text-sm">
        {turns.length === 0 && (
          <div className="space-y-2 text-gray-600">
            <p>{tr("Select blocks on the board (click, or Shift+drag) and ask about them. Nothing selected = the whole board.")}</p>
            <p className="text-xs text-gray-500">
              {tr("The answer comes from your model in Settings (free Groq by default) — a sparring partner, not the truth: check facts with the owner. For a deeper talk use “Copy for Claude”.")}
            </p>
          </div>
        )}
        {turns.map((t, i) => t.role === "user" ? (
          <div key={i} className="ms-6 rounded-lg bg-indigo-50 px-3 py-2">
            {t.selection && <p className="text-[11px] text-indigo-500 whitespace-pre-line line-clamp-4 mb-1">{t.selection}</p>}
            <p className="text-indigo-950 whitespace-pre-line">{t.text}</p>
          </div>
        ) : (
          <div key={i} className="rounded-lg border border-gray-100 px-3 py-2 space-y-1.5">
            <div className="text-gray-800 break-words"><Markdown text={t.text} /></div>
            <div className="flex flex-wrap items-center gap-2 text-[11px] text-gray-400">
              <span title={t.fallback}>{t.model}{t.fallback ? ` ${tr("(fallback)")}` : ""}</span>
              <button onClick={() => copy(i)} className="inline-flex items-center gap-0.5 hover:text-indigo-700">
                {copied === i ? <Check className="w-3 h-3" /> : <Copy className="w-3 h-3" />} {tr("Copy")}
              </button>
              <button disabled={t.saved} onClick={() => saveAsNote(i)} className="inline-flex items-center gap-0.5 hover:text-indigo-700 disabled:text-emerald-600">
                {t.saved ? <Check className="w-3 h-3" /> : <NotebookPen className="w-3 h-3" />} {t.saved ? tr("Saved to notes") : tr("Save to notes")}
              </button>
            </div>
          </div>
        ))}
        {busy && <p className="inline-flex items-center gap-1.5 text-gray-500"><Loader2 className="w-3.5 h-3.5 animate-spin" /> {tr("Thinking…")}</p>}
        {error && <p className="text-xs text-red-700 bg-red-50 rounded px-2 py-1">{error}</p>}
        <div ref={end} />
      </div>

      <div className="border-t border-gray-100 p-3 space-y-2">
        <p className="text-[11px] text-gray-500 line-clamp-2" title={selection}>
          {selection ? tr("About the selection: {x}", { x: selection.replace(/\n/g, " · ") }) : tr("About the whole board")}
        </p>
        {turns.length === 0 && (
          <div className="flex flex-wrap gap-1">
            {QUICK.map((text) => tr(text)).map((q) => (
              <button key={q} disabled={busy} onClick={() => ask(q)}
                className="px-2 py-1 text-xs rounded-full border border-gray-200 text-gray-700 hover:border-indigo-300 hover:text-indigo-700 disabled:opacity-50">{q}</button>
            ))}
          </div>
        )}
        <form onSubmit={(e) => { e.preventDefault(); ask(question); }} className="flex gap-2">
          <textarea rows={2} value={question} onChange={(e) => setQuestion(e.target.value)} placeholder={tr("Your question")}
            onKeyDown={(e) => { if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); ask(question); } }}
            className="flex-1 px-2.5 py-1.5 text-sm border border-gray-200 rounded-lg resize-none focus:outline-none focus:ring-2 focus:ring-indigo-500" />
          <button type="submit" disabled={busy || !question.trim()} className="self-end p-2 rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-50" aria-label={tr("Ask")}>
            <Send className="rtl:-scale-x-100 w-4 h-4" />
          </button>
        </form>
      </div>
    </aside>
  );
}
