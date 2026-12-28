"use client";

import { useState } from "react";
import {
  Bot, Check, Loader2, MessageSquare, Pencil, RotateCcw, Search, Send, Sparkles, ThumbsDown, ThumbsUp, Trash2, X,
} from "lucide-react";
import { locale, msg, tr, useLang } from "@/lib/i18n";
import { TRAIT_KIND_LABEL, type TraitKind } from "@/services/prospects.service";
import {
  TRAIT_IDEA_STATUS_LABEL, traitIdeasService, type SaveTraitIdea, type TraitIdea, type TraitIdeaStance,
} from "@/services/traitIdeas.service";
import { apiError } from "@/services/projects.service";
import { cleanPoints, PointsFields, pointsText } from "../PointsFields";
import { STATUS_STYLE } from "./styles";

const KINDS = Object.keys(TRAIT_KIND_LABEL) as TraitKind[];
const STANCES: { stance: TraitIdeaStance; label: string; icon: typeof ThumbsUp; on: string }[] = [
  { stance: "for", label: msg("For"), icon: ThumbsUp, on: "bg-emerald-600 text-white border-emerald-600" },
  { stance: "against", label: msg("Against"), icon: ThumbsDown, on: "bg-red-600 text-white border-red-600" },
  { stance: "note", label: msg("Remark"), icon: MessageSquare, on: "bg-gray-700 text-surface border-gray-700" },
];
const when = (iso: string) => new Date(iso).toLocaleString(locale(), { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });

interface Props {
  /** null = a new card. */
  idea: TraitIdea | null;
  canEdit: boolean;
  /** The group's name; null = the board of all businesses. */
  groupTitle: string | null;
  onCreate?: (body: SaveTraitIdea) => Promise<void>;
  onChanged: (idea: TraitIdea) => void;
  onRemoved: (id: string) => void;
  /** A card was accepted: the board reloads its characteristics. */
  onAccepted: () => void;
  /** Ask the model about this card. */
  onAsk: () => void;
  onClose: () => void;
}

/** One card beside the board: what it says, the arguments, and the decision (only a person accepts or rejects). */
export function IdeaPanel({ idea, canEdit, groupTitle, onCreate, onChanged, onRemoved, onAccepted, onAsk, onClose }: Props) {
  useLang();
  const [editing, setEditing] = useState(idea === null);
  const [rejecting, setRejecting] = useState(false);
  const [reason, setReason] = useState("");
  const [stance, setStance] = useState<TraitIdeaStance>("for");
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const forWhom = groupTitle ? tr("the group “{groupTitle}”", { groupTitle }) : tr("all businesses");

  async function run(action: () => Promise<TraitIdea | void>, after?: () => void) {
    setBusy(true);
    setError("");
    try {
      const result = await action();
      if (result) onChanged(result);
      after?.();
    } catch (e) {
      setError(apiError(e, tr("Could not save.")));
    } finally {
      setBusy(false);
    }
  }

  const shell = "w-full max-w-[24rem] sm:w-96 shrink-0 border-s border-gray-100 bg-white flex flex-col min-h-0 absolute inset-y-0 end-0 z-10 sm:static shadow-lg sm:shadow-none";
  const header = (title: string) => (
    <div className="flex items-center gap-2 px-3 py-2 border-b border-gray-100">
      <h2 className="text-sm font-semibold text-gray-900 truncate">{title}</h2>
      <button onClick={onClose} className="ms-auto p-1 rounded text-gray-400 hover:bg-gray-100" aria-label={tr("Close")}><X className="w-4 h-4" /></button>
    </div>
  );

  if (editing) {
    return (
      <aside className={shell}>
        {header(idea ? tr("Change the card") : tr("New card"))}
        <div className="flex-1 min-h-0 overflow-y-auto p-3">
          <IdeaForm initial={idea} error={error}
            onCancel={() => (idea ? setEditing(false) : onClose())}
            onSave={async (body) => {
              setError("");
              try {
                if (idea) {
                  onChanged(await traitIdeasService.update(idea.id, body));
                  setEditing(false);
                } else await onCreate?.(body);
              } catch (e) {
                setError(apiError(e, tr("Could not save the card.")));
              }
            }} />
        </div>
      </aside>
    );
  }
  if (!idea) return null;

  const open = idea.status === "proposed" || idea.status === "discussing";
  const canReopen = idea.status === "rejected" || idea.traitDeleted;
  const btn = "inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border disabled:opacity-50";

  return (
    <aside className={shell}>
      {header(tr("Card"))}
      <div className="flex-1 min-h-0 overflow-y-auto px-3 py-3 space-y-3 text-sm">
        <div className="space-y-1.5">
          <div className="flex items-start gap-2">
            <p className={`flex-1 text-base font-semibold text-gray-900 break-words ${idea.status === "rejected" ? "line-through" : ""}`}>{idea.name}</p>
            <span className={`shrink-0 text-xs px-2 py-0.5 rounded-full ${STATUS_STYLE[idea.status].badge}`}>
              {idea.traitDeleted ? tr("Accepted, deleted since") : tr(TRAIT_IDEA_STATUS_LABEL[idea.status])}
            </span>
          </div>
          <p className="text-xs text-gray-500">
            {tr("{trait_kind_label}{x} · for {forWhom}", { trait_kind_label: tr(TRAIT_KIND_LABEL[idea.kind]), x: idea.kind === "choice" ? `: ${idea.options.join(" · ")}` : "", forWhom })}
          </p>
          <p className="text-xs text-amber-800">{idea.weight > 0 ? tr("Points: {weight}", { weight: pointsText(idea.weight, idea.pointsFor) }) : tr("Gives no points to the score")}</p>
          {idea.why && <p className="text-gray-800 whitespace-pre-line"><span className="text-xs font-medium text-gray-500 block">{tr("Why it matters")}</span>{idea.why}</p>}
          {idea.howToCheck && (
            <p className="text-gray-800 whitespace-pre-line">
              <span className="text-xs font-medium text-gray-500 block"><Search className="inline w-3 h-3 -mt-0.5" /> {tr("How to check")}</span>{idea.howToCheck}
            </p>
          )}
          <p className="text-[11px] text-gray-500">
            {tr("Proposed by")} {idea.byAssistant && <Bot className="inline w-3 h-3 -mt-0.5" />} {idea.proposedBy} · {when(idea.createdAt)}
          </p>
          {idea.status === "rejected" && (
            <p className="text-xs text-red-800 bg-red-50 rounded px-2 py-1">{tr("Rejected by {decidedBy}: {reason}", { decidedBy: idea.decidedBy, reason: idea.reason })}</p>
          )}
          {idea.status === "accepted" && !idea.traitDeleted && (
            <p className="text-xs text-emerald-800 bg-emerald-50 rounded px-2 py-1">
              {tr("Accepted by {decidedBy}{x}: it is a characteristic of {forWhom} now — mark it on each business card.", { decidedBy: idea.decidedBy, x: idea.decidedAt ? ` · ${when(idea.decidedAt)}` : "", forWhom })}
            </p>
          )}
          {idea.traitDeleted && <p className="text-xs text-gray-600 bg-gray-50 rounded px-2 py-1">{tr("Its characteristic was deleted. Reopen the card to discuss it again.")}</p>}
        </div>

        {error && <p className="text-xs text-red-700 bg-red-50 rounded px-2 py-1">{error}</p>}

        {canEdit && (
          rejecting ? (
            <form className="space-y-2" onSubmit={(e) => {
              e.preventDefault();
              run(() => traitIdeasService.reject(idea.id, reason), () => { setRejecting(false); setReason(""); });
            }}>
              <label className="block text-xs font-medium text-gray-600">{tr("Why reject it? The reason stays on the card, so it is not proposed again.")}</label>
              <textarea rows={2} autoFocus required maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)}
                placeholder={tr("All of them have it · hard to check · tells nothing about what to offer")}
                className="w-full px-2.5 py-1.5 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-red-400" />
              <div className="flex gap-2">
                <button type="submit" disabled={busy || !reason.trim()} className={`${btn} bg-red-600 border-red-600 text-white hover:bg-red-700`}>{tr("Reject")}</button>
                <button type="button" onClick={() => setRejecting(false)} className={`${btn} border-transparent text-gray-600 hover:bg-gray-100`}>{tr("Cancel")}</button>
              </div>
            </form>
          ) : (
            <div className="flex flex-wrap gap-1.5">
              {open && (
                <button disabled={busy} className={`${btn} bg-emerald-600 border-emerald-600 text-white hover:bg-emerald-700`}
                  onClick={() => {
                    if (window.confirm(tr("Accept “{name}”? It becomes a characteristic of {forWhom}.", { name: idea.name, forWhom })))
                      run(() => traitIdeasService.accept(idea.id), onAccepted);
                  }}>
                  <Check className="w-3.5 h-3.5" /> {tr("Accept")}
                </button>
              )}
              {open && (
                <button disabled={busy} onClick={() => setRejecting(true)} className={`${btn} border-red-200 text-red-700 hover:bg-red-50`}>
                  <X className="w-3.5 h-3.5" /> {tr("Reject")}
                </button>
              )}
              {canReopen && (
                <button disabled={busy} onClick={() => run(() => traitIdeasService.reopen(idea.id))} className={`${btn} border-gray-200 text-gray-700 hover:bg-gray-50`}>
                  <RotateCcw className="w-3.5 h-3.5" /> {tr("Back to discussion")}
                </button>
              )}
              {(open || canReopen) && (
                <button disabled={busy} onClick={() => setEditing(true)} className={`${btn} border-gray-200 text-gray-700 hover:bg-gray-50`}>
                  <Pencil className="w-3.5 h-3.5" /> {tr("Change")}
                </button>
              )}
              <button disabled={busy} title={tr("Take the card off the board (an accepted card's characteristic stays)")}
                onClick={() => {
                  if (window.confirm(tr("Take “{name}” off the board?{x}", { name: idea.name, x: idea.status === "accepted" && !idea.traitDeleted ? ` ${tr("The characteristic stays.")}` : "" })))
                    run(() => traitIdeasService.remove(idea.id), () => onRemoved(idea.id));
                }}
                className={`${btn} border-transparent text-gray-400 hover:text-red-600 hover:bg-red-50`} aria-label={tr("Delete the card")}>
                <Trash2 className="w-3.5 h-3.5" />
              </button>
              {busy && <Loader2 className="w-4 h-4 animate-spin text-gray-400 self-center" />}
            </div>
          )
        )}
        <button onClick={onAsk} className="inline-flex items-center gap-1 text-xs text-indigo-700 hover:underline">
          <Sparkles className="w-3.5 h-3.5" /> {tr("Ask the model about this card")}
        </button>

        <div className="border-t border-gray-100 pt-3 space-y-2">
          <p className="text-xs font-medium text-gray-500 uppercase tracking-wide">{tr("Arguments")}</p>
          {idea.comments.length === 0 && <p className="text-xs text-gray-400">{tr("None yet.")}</p>}
          {idea.comments.map((c) => {
            const s = STANCES.find((x) => x.stance === c.stance) ?? STANCES[2];
            const Icon = s.icon;
            return (
              <div key={c.id} className="group flex gap-2">
                <Icon className={`w-3.5 h-3.5 mt-0.5 shrink-0 ${c.stance === "for" ? "text-emerald-600" : c.stance === "against" ? "text-red-600" : "text-gray-400"}`} />
                <div className="flex-1 min-w-0">
                  <p className="text-gray-800 whitespace-pre-line break-words">{c.text}</p>
                  <p className="text-[11px] text-gray-400">{c.byAssistant && <Bot className="inline w-3 h-3 -mt-0.5" />} {c.authorName} · {when(c.createdAt)}</p>
                </div>
                {canEdit && (
                  <button onClick={() => run(() => traitIdeasService.removeComment(idea.id, c.id))} disabled={busy}
                    className="opacity-0 group-hover:opacity-100 p-0.5 text-gray-300 hover:text-red-600" aria-label={tr("Delete the argument")}>
                    <Trash2 className="w-3 h-3" />
                  </button>
                )}
              </div>
            );
          })}
        </div>
      </div>

      {canEdit && (
        <form className="border-t border-gray-100 p-3 space-y-2" onSubmit={(e) => {
          e.preventDefault();
          if (text.trim()) run(() => traitIdeasService.comment(idea.id, stance, text), () => setText(""));
        }}>
          <div className="flex gap-1">
            {STANCES.map((s) => (
              <button key={s.stance} type="button" onClick={() => setStance(s.stance)}
                className={`inline-flex items-center gap-1 px-2 py-1 text-xs rounded-full border ${stance === s.stance ? s.on : "border-gray-200 text-gray-600 hover:bg-gray-50"}`}>
                <s.icon className="w-3 h-3" /> {tr(s.label)}
              </button>
            ))}
          </div>
          <div className="flex gap-2">
            <textarea rows={2} maxLength={1000} value={text} onChange={(e) => setText(e.target.value)} placeholder={tr("Your argument")}
              onKeyDown={(e) => { if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); if (text.trim()) run(() => traitIdeasService.comment(idea.id, stance, text), () => setText("")); } }}
              className="flex-1 px-2.5 py-1.5 text-sm border border-gray-200 rounded-lg resize-none focus:outline-none focus:ring-2 focus:ring-indigo-500" />
            <button type="submit" disabled={busy || !text.trim()} className="self-end p-2 rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-50" aria-label={tr("Add the argument")}>
              <Send className="rtl:-scale-x-100 w-4 h-4" />
            </button>
          </div>
        </form>
      )}
    </aside>
  );
}

/** Name, kind, options, why it matters and how to check it. */
function IdeaForm({ initial, error, onSave, onCancel }: {
  initial: TraitIdea | null;
  error: string;
  onSave: (body: SaveTraitIdea) => Promise<void>;
  onCancel: () => void;
}) {
  useLang();
  const [name, setName] = useState(initial?.name ?? "");
  const [kind, setKind] = useState<TraitKind>(initial?.kind ?? "yes_no");
  const [optionsText, setOptionsText] = useState((initial?.options ?? []).join("\n"));
  const [why, setWhy] = useState(initial?.why ?? "");
  const [how, setHow] = useState(initial?.howToCheck ?? "");
  const [points, setPoints] = useState({ weight: initial?.weight ?? 0, pointsFor: initial?.pointsFor ?? [] });
  const [saving, setSaving] = useState(false);
  const options = kind === "choice" ? optionsText.split("\n").map((o) => o.trim()).filter(Boolean) : [];
  const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500";
  const label = "block text-xs font-medium text-gray-600 mb-1";

  return (
    <form className="space-y-3" onSubmit={async (e) => {
      e.preventDefault();
      setSaving(true);
      try {
        await onSave({
          name, kind, why: why.trim() || null, howToCheck: how.trim() || null,
          options, ...cleanPoints(kind, options, points),
        });
      } finally {
        setSaving(false);
      }
    }}>
      <div>
        <label className={label}>{tr("Characteristic *")}</label>
        <input required autoFocus maxLength={100} className={input} value={name} onChange={(e) => setName(e.target.value)}
          placeholder={tr("Emergency calls at night, Online booking, Licensed…")} />
      </div>
      <div>
        <label className={label}>{tr("Kind")}</label>
        <select className={input} value={kind} onChange={(e) => setKind(e.target.value as TraitKind)}>
          {KINDS.map((k) => <option key={k} value={k}>{tr(TRAIT_KIND_LABEL[k])}</option>)}
        </select>
      </div>
      {kind === "choice" && (
        <div>
          <label className={label}>{tr("Options, one per line (at least two)")}</label>
          <textarea rows={3} className={input} value={optionsText} onChange={(e) => setOptionsText(e.target.value)} placeholder={tr("Private homes\nBusinesses\nBoth")} />
        </div>
      )}
      <PointsFields kind={kind} options={options} value={points} onChange={setPoints} />
      <div>
        <label className={label}>{tr("Why it matters — what changes when a business has it or not")}</label>
        <textarea rows={3} maxLength={500} className={input} value={why} onChange={(e) => setWhy(e.target.value)}
          placeholder={tr("Answers calls at night → offer a bot that takes the request and books a visit")} />
      </div>
      <div>
        <label className={label}>{tr("How to check")}</label>
        <input maxLength={300} className={input} value={how} onChange={(e) => setHow(e.target.value)} placeholder={tr("Google Maps hours, the website, a call")} />
      </div>
      {error && <p className="text-xs text-red-700 bg-red-50 rounded px-2 py-1">{error}</p>}
      <div className="flex gap-2">
        <button type="submit" disabled={saving} className="px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
          {saving ? tr("Saving…") : initial ? tr("Save") : tr("Put on the board")}
        </button>
        <button type="button" onClick={onCancel} className="px-4 py-2 text-sm rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
      </div>
    </form>
  );
}
