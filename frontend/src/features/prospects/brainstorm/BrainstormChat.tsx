"use client";

import { useEffect, useRef, useState } from "react";
import { Check, Copy, Loader2, Plus, RotateCcw, Send, X } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import type { ChatTurn } from "@/services/boards.service";
import { TRAIT_KIND_LABEL, type TraitKind } from "@/services/prospects.service";
import { traitIdeasService, type SaveTraitIdea, type TraitIdea, type TraitIdeaSuggestion } from "@/services/traitIdeas.service";
import { apiError } from "@/services/projects.service";
import { pointsText } from "../PointsFields";
import { Markdown } from "@/features/boards/Markdown";

const QUICK = [
  msg("Which characteristics matter for these businesses?"),
  msg("Which cards would you accept and which reject — and why?"),
  msg("How many points to give each card — and why?"),
  msg("What of this is hard to check from outside?"),
  msg("What is missing to see what to offer them?"),
];

interface Turn extends ChatTurn {
  /** The card the question was about (user turns). */
  about?: string;
  model?: string;
  fallback?: string;
  suggestions?: (TraitIdeaSuggestion & { added?: boolean })[];
}

interface Props {
  groupId: string | null;
  /** The card the next question is about; null = the whole board. */
  focus: TraitIdea | null;
  canEdit: boolean;
  onAdd: (body: SaveTraitIdea) => Promise<TraitIdea>;
  onClearFocus: () => void;
  onClose: () => void;
}

/**
 * A conversation with the user's model about the board (or one card). Cards it suggests come as buttons: a person decides
 * which go on the board, and they stay proposals there until a person accepts them. The conversation is kept only on this page.
 */
export function BrainstormChat({ groupId, focus, canEdit, onAdd, onClearFocus, onClose }: Props) {
  useLang();
  const [turns, setTurns] = useState<Turn[]>([]);
  const [question, setQuestion] = useState("");
  const [busy, setBusy] = useState(false);
  const [adding, setAdding] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [copied, setCopied] = useState<number | null>(null);
  const end = useRef<HTMLDivElement>(null);

  useEffect(() => { end.current?.scrollIntoView({ behavior: "smooth", block: "end" }); }, [turns.length, busy]);

  async function ask(q: string) {
    const text = q.trim();
    if (!text || busy) return;
    setBusy(true);
    setError("");
    const history: ChatTurn[] = turns.map(({ role, text: t, about }) => ({
      role, text: role === "user" && about ? `About the card “${about}”:\n${t}` : t,
    }));
    setTurns((ts) => [...ts, { role: "user", text, about: focus?.name }]);
    setQuestion("");
    try {
      const a = await traitIdeasService.discuss({ groupId, ideaId: focus?.id ?? null, question: text, history });
      setTurns((ts) => [...ts, {
        role: "assistant", text: a.answer, model: a.model, suggestions: a.suggestions,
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

  async function put(turn: number, n: number) {
    const t = turns[turn];
    const s = t.suggestions?.[n];
    if (!s) return;
    const key = `${turn}:${n}`;
    setAdding(key);
    setError("");
    try {
      await onAdd({ name: s.name, kind: s.kind as TraitKind, options: s.options, why: s.why, howToCheck: s.howToCheck, weight: s.weight, pointsFor: s.pointsFor, fromModel: t.model });
      setTurns((ts) => ts.map((x, i) => (i === turn ? { ...x, suggestions: x.suggestions?.map((y, j) => (j === n ? { ...y, added: true } : y)) } : x)));
    } catch (e) {
      setError(apiError(e, tr("Could not put the card on the board.")));
    } finally {
      setAdding(null);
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
        <h2 className="text-sm font-semibold text-gray-900">{tr("Discuss with the model")}</h2>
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
            <p>{tr("Ask what matters for these businesses, or argue about the cards. The model sees the whole board: the cards, the arguments and why some were rejected.")}</p>
            <p className="text-xs text-gray-500">
              {tr("Cards it suggests come as buttons below its answer. Nothing goes on the board until you press one, and only you accept a card. The answer comes from your model in Settings (free Groq by default).")}
            </p>
          </div>
        )}
        {turns.map((t, i) => t.role === "user" ? (
          <div key={i} className="ms-6 rounded-lg bg-indigo-50 px-3 py-2">
            {t.about && <p className="text-[11px] text-indigo-500 mb-1">{tr("About “{about}”", { about: t.about })}</p>}
            <p className="text-indigo-950 whitespace-pre-line">{t.text}</p>
          </div>
        ) : (
          <div key={i} className="rounded-lg border border-gray-100 px-3 py-2 space-y-2">
            <div className="text-gray-800 break-words"><Markdown text={t.text} /></div>
            {t.suggestions && t.suggestions.length > 0 && (
              <div className="space-y-1.5">
                <p className="text-[11px] font-medium text-gray-500 uppercase tracking-wide">{tr("Suggested cards")}</p>
                {t.suggestions.map((s, n) => (
                  <div key={n} className={`rounded-lg border px-2 py-1.5 ${s.problem ? "border-gray-100 bg-gray-50" : "border-indigo-100"}`}>
                    <div className="flex items-start gap-2">
                      <div className="flex-1 min-w-0">
                        <p className="font-medium text-gray-900 break-words">{s.name}</p>
                        <p className="text-[11px] text-gray-500">
                          {tr(TRAIT_KIND_LABEL[s.kind as TraitKind] ?? s.kind)}{s.options.length ? `: ${s.options.join(" · ")}` : ""}{s.weight ? ` · ${pointsText(s.weight, s.pointsFor)}` : ""}
                        </p>
                      </div>
                      {s.added ? (
                        <span className="text-xs text-emerald-700 inline-flex items-center gap-0.5"><Check className="w-3 h-3" /> {tr("On the board")}</span>
                      ) : canEdit && !s.problem && (
                        <button onClick={() => put(i, n)} disabled={adding !== null}
                          className="shrink-0 inline-flex items-center gap-0.5 px-2 py-1 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-50">
                          {adding === `${i}:${n}` ? <Loader2 className="w-3 h-3 animate-spin" /> : <Plus className="w-3 h-3" />} {tr("Put on the board")}
                        </button>
                      )}
                    </div>
                    {s.why && <p className="text-xs text-gray-700 mt-0.5">{s.why}</p>}
                    {s.howToCheck && <p className="text-[11px] text-gray-500">{tr("Check: {howToCheck}", { howToCheck: s.howToCheck })}</p>}
                    {s.problem && !s.added && <p className="text-[11px] text-gray-500 mt-0.5">{s.problem}</p>}
                  </div>
                ))}
              </div>
            )}
            <div className="flex flex-wrap items-center gap-2 text-[11px] text-gray-400">
              <span title={t.fallback}>{t.model}{t.fallback ? ` ${tr("(fallback)")}` : ""}</span>
              <button onClick={() => copy(i)} className="inline-flex items-center gap-0.5 hover:text-indigo-700">
                {copied === i ? <Check className="w-3 h-3" /> : <Copy className="w-3 h-3" />} {tr("Copy")}
              </button>
            </div>
          </div>
        ))}
        {busy && <p className="inline-flex items-center gap-1.5 text-gray-500"><Loader2 className="w-3.5 h-3.5 animate-spin" /> {tr("Thinking…")}</p>}
        {error && <p className="text-xs text-red-700 bg-red-50 rounded px-2 py-1">{error}</p>}
        <div ref={end} />
      </div>

      <div className="border-t border-gray-100 p-3 space-y-2">
        <p className="text-[11px] text-gray-500 flex items-center gap-1">
          {focus ? (
            <>{tr("About the card “{name}”", { name: focus.name })}
              <button onClick={onClearFocus} className="text-indigo-700 hover:underline ms-1">{tr("ask about the whole board")}</button></>
          ) : tr("About the whole board")}
        </p>
        {turns.length === 0 && (
          <div className="flex flex-wrap gap-1">
            {QUICK.map((text) => tr(text)).map((q) => (
              <button key={q} disabled={busy} onClick={() => ask(q)}
                className="px-2 py-1 text-xs rounded-full border border-gray-200 text-gray-700 hover:border-indigo-300 hover:text-indigo-700 disabled:opacity-50 text-start">{q}</button>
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
