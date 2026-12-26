"use client";

import { useEffect, useState } from "react";
import { Bot, Loader2, Pencil, Plus } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import {
  prospectsService, type ContactKind, type ContactOutcome, type ProspectContact,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { israelDateTime } from "@/lib/israelTime";
import { KIND_LABEL, OUTCOME_LABEL, OUTCOME_STYLE } from "./constants";

const KINDS: ContactKind[] = ["Call", "Message", "Visit", "Note"];
const OUTCOMES: ContactOutcome[] = ["None", "NoAnswer", "Replied", "Interested", "NotNow", "Refused"];

const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";
const label = "block text-xs font-medium text-gray-600 mb-1";

interface Props {
  prospectId: string;
  canEdit: boolean;
  doNotContact: boolean;
  /** The card's next contact: a date already planned (say, a meeting's next step) is not replaced unless asked. */
  nextContactAt: string | null;
  /** Bumped by the parent when something else wrote to the log (a meeting step). */
  reloadKey: number;
  /** A contact changed the card (stage, next contact, "do not contact"): the parent reloads it. */
  onLogged: () => void;
}

/** Everything that happened with the business, newest first: calls, messages, visits, notes and meeting steps. */
export function ContactLog({ prospectId, canEdit, doNotContact, nextContactAt, reloadKey, onLogged }: Props) {
  useLang();
  const [items, setItems] = useState<ProspectContact[] | null>(null);
  const [adding, setAdding] = useState(false);
  const [kind, setKind] = useState<ContactKind>("Call");
  const [outcome, setOutcome] = useState<ContactOutcome>("None");
  const [text, setText] = useState("");
  const [when, setWhen] = useState("");
  const [planFollowUp, setPlanFollowUp] = useState(true);
  /** A future next contact found when the form opened: shown, and kept unless the box is ticked. */
  const [planned, setPlanned] = useState<string | null>(null);
  const [editing, setEditing] = useState<{ id: string; text: string; outcome: ContactOutcome } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    prospectsService.contacts(prospectId)
      .then((list) => { if (!cancelled) setItems(list); })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the log."))); });
    return () => { cancelled = true; };
  }, [prospectId, reloadKey, reload]);

  async function act(action: () => Promise<unknown>) {
    setBusy(true);
    setError("");
    try {
      await action();
      setReload((n) => n + 1);
      onLogged();
      return true;
    } catch (e) {
      setError(apiError(e, tr("Could not save.")));
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function add(e: React.FormEvent) {
    e.preventDefault();
    const ok = await act(() => prospectsService.logContact(prospectId, {
      kind, outcome: kind === "Note" ? "None" : outcome, text: text.trim() || undefined, occurredAtLocal: when || null, planFollowUp,
    }));
    if (ok) {
      setAdding(false);
      setText("");
      setWhen("");
      setOutcome("None");
    }
  }

  const reaches = kind !== "Note";
  // While "do not contact" is on, only notes can be written (a contact is refused by the server too).
  const kinds = doNotContact ? (["Note"] as ContactKind[]) : KINDS;

  return (
    <section className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center gap-2">
        <h2 className="text-sm font-semibold text-gray-900">{tr("Communication log")}</h2>
        {canEdit && !adding && (
          <button onClick={() => {
            const future = nextContactAt && new Date(nextContactAt).getTime() > Date.now() ? nextContactAt : null;
            setPlanned(future);
            setPlanFollowUp(future === null);
            setAdding(true);
            setKind(doNotContact ? "Note" : "Call");
          }}
            className="ms-auto inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border border-indigo-200 text-indigo-700 hover:bg-indigo-50">
            <Plus className="w-3.5 h-3.5" /> {tr("Write down")}
          </button>
        )}
      </div>

      {adding && (
        <form onSubmit={add} className="border border-gray-100 rounded-lg p-3 space-y-2 bg-gray-50/60">
          <div className="grid gap-2 sm:grid-cols-3">
            <div>
              <label className={label}>{tr("What")}</label>
              <select className={input} value={kind} onChange={(e) => setKind(e.target.value as ContactKind)}>
                {kinds.map((k) => <option key={k} value={k}>{tr(KIND_LABEL[k])}</option>)}
              </select>
            </div>
            {reaches && (
              <div>
                <label className={label}>{tr("Result")}</label>
                <select className={input} value={outcome} onChange={(e) => setOutcome(e.target.value as ContactOutcome)}>
                  {OUTCOMES.map((o) => <option key={o} value={o}>{tr(OUTCOME_LABEL[o])}</option>)}
                </select>
              </div>
            )}
            <div>
              <label className={label}>{tr("When (Israel time)")}</label>
              <input type="datetime-local" className={input} value={when} onChange={(e) => setWhen(e.target.value)} title={tr("Empty = now")} />
            </div>
          </div>
          <textarea rows={2} className={input} value={text} onChange={(e) => setText(e.target.value)}
            placeholder={reaches ? tr("What was said (short)") : tr("The note")} required={!reaches} />
          {reaches && outcome !== "Refused" && (
            <label className="inline-flex items-center gap-1.5 text-xs text-gray-600">
              <input type="checkbox" checked={planFollowUp} onChange={(e) => setPlanFollowUp(e.target.checked)} />
              {planned ? `${tr("Replace the planned next contact with")}: ` : `${tr("Plan the next contact")} `}
              ({outcome === "NotNow" ? tr("in a month") : outcome === "Replied" || outcome === "Interested" ? tr("tomorrow — your move") : tr("in 4 days")})
              {planned && <span className="text-gray-500">{tr("· now planned for {planned}", { planned: israelDateTime(planned) })}</span>}
            </label>
          )}
          {outcome === "Refused" && reaches && (
            <p className="text-xs text-red-700 bg-red-50 rounded px-2 py-1">
              {tr("Saving marks the business “do not contact”: no more drafts or follow-ups, planned meetings are cancelled.")}
            </p>
          )}
          <div className="flex gap-2">
            <button type="submit" disabled={busy}
              className="inline-flex items-center gap-1 px-3 py-1.5 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
              {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Save")}
            </button>
            <button type="button" onClick={() => setAdding(false)} className="px-3 py-1.5 text-xs rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
          </div>
        </form>
      )}

      {error && <p className="text-sm text-red-700">{error}</p>}

      {items === null ? (
        <div className="flex justify-center py-4"><Loader2 className="w-5 h-5 animate-spin text-gray-400" /></div>
      ) : items.length === 0 ? (
        <p className="text-sm text-gray-500">{tr("Nothing written down yet.")}</p>
      ) : (
        <ol className="space-y-2">
          {items.map((c) => (
            <li key={c.id} className="text-sm border-s-2 border-gray-200 ps-3">
              <div className="flex flex-wrap items-center gap-1.5 text-xs text-gray-500">
                <span className="font-medium text-gray-700">{israelDateTime(c.occurredAt)}</span>
                <span className="px-1.5 py-0.5 rounded bg-gray-100 text-gray-700">{tr(KIND_LABEL[c.kind])}</span>
                {c.outcome !== "None" && <span className={`px-1.5 py-0.5 rounded ${OUTCOME_STYLE[c.outcome]}`}>{tr(OUTCOME_LABEL[c.outcome])}</span>}
                {c.automatic && <span className="inline-flex items-center gap-0.5" title={tr("Written by the system")}><Bot className="w-3 h-3" /></span>}
                {c.createdByName && <span>· {c.createdByName}</span>}
                {c.editedAt && <span title={tr("Changed by {editedByName} on {editedAt}", { editedByName: c.editedByName ?? "?", editedAt: israelDateTime(c.editedAt) })}>{tr("· edited")}</span>}
                {canEdit && !c.automatic && editing?.id !== c.id && (
                  <button onClick={() => setEditing({ id: c.id, text: c.text, outcome: c.outcome })} className="ms-1 text-gray-400 hover:text-indigo-600" title={tr("Correct")}>
                    <Pencil className="w-3 h-3" />
                  </button>
                )}
              </div>
              {editing?.id === c.id ? (
                <div className="mt-1 space-y-1.5">
                  <textarea rows={2} className={input} value={editing.text} onChange={(e) => setEditing({ ...editing, text: e.target.value })} />
                  <div className="flex flex-wrap gap-2 items-center">
                    {c.kind !== "Note" && (
                      <select className={`${input} w-auto`} value={editing.outcome} onChange={(e) => setEditing({ ...editing, outcome: e.target.value as ContactOutcome })}>
                        {OUTCOMES.map((o) => <option key={o} value={o}>{tr(OUTCOME_LABEL[o])}</option>)}
                      </select>
                    )}
                    <button disabled={busy} onClick={async () => { if (await act(() => prospectsService.editContact(prospectId, c.id, editing))) setEditing(null); }}
                      className="px-3 py-1.5 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Save")}</button>
                    <button onClick={() => setEditing(null)} className="px-3 py-1.5 text-xs rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
                  </div>
                </div>
              ) : (
                c.text && <p className="text-gray-700 whitespace-pre-line mt-0.5">{c.automatic ? trServer(c.text) : c.text}</p>
              )}
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
