"use client";

import { useEffect, useState } from "react";
import { CalendarClock, CalendarPlus, ChevronDown, ChevronRight, Copy, FileText, Loader2, RefreshCw } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import {
  prospectsService, type Meeting, type MeetingTexts, type Prospect, type ProspectLanguage,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { israelDate, israelDateTime, israelInputInDays, toIsraelInput } from "@/lib/israelTime";
import { MEETING_STATE_LABEL } from "./constants";

const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";
const label = "block text-xs font-medium text-gray-600 mb-1";
const btn = "inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border disabled:opacity-60";
const LANGS: [ProspectLanguage, string][] = [["he", "עברית"], ["ru", "Русский"], ["en", "English"]];

const STATE_STYLE: Record<Meeting["state"], string> = {
  Scheduled: "bg-violet-50 text-violet-700",
  Held: "bg-emerald-50 text-emerald-700",
  Cancelled: "bg-gray-100 text-gray-500",
  NoShow: "bg-red-50 text-red-700",
};

interface Props {
  prospect: Prospect;
  canEdit: boolean;
  now: number;
  /** A meeting step changed the card or wrote to the log: the parent reloads both. */
  onChanged: () => void;
}

/** Meetings with the business: plan, prepare, move, sum up. Times are Israel time. */
export function MeetingsSection({ prospect, canEdit, now, onChanged }: Props) {
  useLang();
  const [items, setItems] = useState<Meeting[] | null>(null);
  const [planning, setPlanning] = useState(false);
  const [plan, setPlan] = useState({ startsAtLocal: "", durationMinutes: 30, location: "", participants: "", language: prospect.language });
  const [open, setOpen] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    prospectsService.meetings(prospect.id).then((list) => {
      if (cancelled) return;
      setItems(list);
      // The planned meeting is what the user works on: open it.
      setOpen((o) => o ?? list.find((m) => m.state === "Scheduled")?.id ?? null);
    }).catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the meetings."))); });
    return () => { cancelled = true; };
  }, [prospect.id, reload]);

  function changed(m?: Meeting) {
    if (m) setItems((list) => (list ?? []).map((x) => (x.id === m.id ? m : x)));
    setReload((n) => n + 1);
    onChanged();
  }

  async function create(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      const m = await prospectsService.createMeeting(prospect.id, {
        startsAtLocal: plan.startsAtLocal, durationMinutes: plan.durationMinutes,
        location: plan.location.trim() || undefined, participants: plan.participants.trim() || undefined, language: plan.language,
      });
      setPlanning(false);
      setOpen(m.id);
      changed();
    } catch (err) {
      setError(apiError(err, tr("Could not plan the meeting.")));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center gap-2">
        <h2 className="text-sm font-semibold text-gray-900">{tr("Meetings")}</h2>
        <span className="text-xs text-gray-400">{tr("Israel time")}</span>
        {canEdit && !planning && !prospect.doNotContact && (
          <button onClick={() => { setPlanning(true); setPlan((p) => ({ ...p, startsAtLocal: p.startsAtLocal || israelInputInDays(now, 1) })); }}
            className={`ms-auto ${btn} border-indigo-200 text-indigo-700 hover:bg-indigo-50`}>
            <CalendarPlus className="w-3.5 h-3.5" /> {tr("Plan a meeting")}
          </button>
        )}
      </div>

      {planning && (
        <form onSubmit={create} className="border border-gray-100 rounded-lg p-3 space-y-2 bg-gray-50/60">
          <div className="grid gap-2 sm:grid-cols-3">
            <div>
              <label className={label}>{tr("When *")}</label>
              <input type="datetime-local" required className={input} value={plan.startsAtLocal} onChange={(e) => setPlan({ ...plan, startsAtLocal: e.target.value })} />
            </div>
            <div>
              <label className={label}>{tr("Minutes")}</label>
              <input type="number" min={5} max={480} className={input} value={plan.durationMinutes} onChange={(e) => setPlan({ ...plan, durationMinutes: Number(e.target.value) || 30 })} />
            </div>
            <div>
              <label className={label}>{tr("Language of intro and questions")}</label>
              <select className={input} value={plan.language} onChange={(e) => setPlan({ ...plan, language: e.target.value as ProspectLanguage })}>
                {LANGS.map(([l, t]) => <option key={l} value={l}>{t}</option>)}
              </select>
            </div>
            <div className="sm:col-span-2">
              <label className={label}>{tr("Where")}</label>
              <input className={input} placeholder={tr("Their address, “phone call” or a video link")} value={plan.location} onChange={(e) => setPlan({ ...plan, location: e.target.value })} />
            </div>
            <div>
              <label className={label}>{tr("Who takes part")}</label>
              <input className={input} placeholder={tr("Owner, manager…")} value={plan.participants} onChange={(e) => setPlan({ ...plan, participants: e.target.value })} />
            </div>
          </div>
          <p className="text-xs text-gray-500">{tr("The preparation (facts, questions, what to offer) is drafted from the card, the site check and the log; you edit it after.")}</p>
          <div className="flex gap-2">
            <button type="submit" disabled={busy} className={`${btn} border-indigo-600 bg-indigo-600 text-white hover:bg-indigo-700`}>
              {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Plan and prepare")}
            </button>
            <button type="button" onClick={() => setPlanning(false)} className={`${btn} border-transparent text-gray-600 hover:bg-gray-100`}>{tr("Cancel")}</button>
          </div>
        </form>
      )}

      {error && <p className="text-sm text-red-700">{error}</p>}

      {items === null ? (
        <div className="flex justify-center py-4"><Loader2 className="w-5 h-5 animate-spin text-gray-400" /></div>
      ) : items.length === 0 ? (
        <p className="text-sm text-gray-500">{tr("No meetings yet.")}</p>
      ) : (
        <div className="space-y-2">
          {items.map((m) => (
            <MeetingItem key={m.id} meeting={m} prospect={prospect} canEdit={canEdit} now={now}
              open={open === m.id} onToggle={() => setOpen(open === m.id ? null : m.id)} onChanged={changed} />
          ))}
        </div>
      )}
    </section>
  );
}

type Panel = "prep" | "move" | "cancel" | "sumup" | "proposal" | null;

function MeetingItem({ meeting: m, prospect, canEdit, now, open, onToggle, onChanged }: {
  meeting: Meeting; prospect: Prospect; canEdit: boolean; now: number; open: boolean; onToggle: () => void; onChanged: (m?: Meeting) => void;
}) {
  useLang();
  const [t, setT] = useState<MeetingTexts>(textsOf(m));
  const [dirty, setDirty] = useState(false);
  const [panel, setPanel] = useState<Panel>(m.state === "Held" ? "sumup" : "prep");
  const [move, setMove] = useState({ at: toIsraelInput(m.startsAt), reason: "" });
  const [cancel, setCancel] = useState({ noShow: false, reason: "" });
  const [next, setNext] = useState({ step: m.nextStep ?? "", at: m.nextStepAt ? toIsraelInput(m.nextStepAt) : israelInputInDays(now, 2, 9), none: false });
  const [proposal, setProposal] = useState<{ text: string; lang: ProspectLanguage } | null>(null);
  const [copied, setCopied] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState("");

  const set = <K extends keyof MeetingTexts>(k: K, v: MeetingTexts[K]) => { setT((x) => ({ ...x, [k]: v })); setDirty(true); };
  const past = new Date(m.startsAt).getTime() <= now + 30 * 60000;
  const rtl = t.language === "he" ? "rtl" : "ltr";

  async function run(name: string, action: () => Promise<Meeting | void>, after?: () => void) {
    setBusy(name);
    setError("");
    try {
      const result = await action();
      if (result) { setT(textsOf(result)); setDirty(false); }
      after?.();
      onChanged(result ?? undefined);
    } catch (e) {
      setError(apiError(e, tr("Something went wrong.")));
    } finally {
      setBusy(null);
    }
  }

  async function redraft(lang: ProspectLanguage) {
    setBusy("prep");
    setError("");
    try {
      const d = await prospectsService.prep(prospect.id, m.id, lang);
      setT((x) => ({ ...x, language: lang, ...d }));
      setDirty(true);
    } catch (e) {
      setError(apiError(e, tr("Could not draft the preparation.")));
    } finally {
      setBusy(null);
    }
  }

  async function copy(name: string, text: string) {
    await navigator.clipboard.writeText(text);
    setCopied(name);
  }

  const area = (key: keyof MeetingTexts, title: string, rows: number, opts: { dir?: "rtl" | "ltr"; hint?: string; copy?: boolean } = {}) => (
    <div>
      <div className="flex items-center gap-2 mb-1">
        <label className="text-xs font-medium text-gray-600">{title}</label>
        {opts.hint && <span className="text-[11px] text-gray-400">{opts.hint}</span>}
        {opts.copy && (t[key] as string | null) && (
          <button type="button" onClick={() => copy(key, String(t[key]))} className="ms-auto text-[11px] text-gray-500 hover:text-indigo-600 inline-flex items-center gap-0.5">
            <Copy className="w-3 h-3" />{copied === key ? tr("Copied") : tr("Copy")}
          </button>
        )}
      </div>
      <textarea rows={rows} dir={opts.dir} readOnly={!canEdit} className={input} value={(t[key] as string | null) ?? ""}
        onChange={(e) => set(key, e.target.value as never)} />
    </div>
  );

  return (
    <div className="border border-gray-100 rounded-lg">
      <button onClick={onToggle} className="w-full flex flex-wrap items-center gap-2 px-3 py-2 text-start hover:bg-gray-50 rounded-lg">
        {open ? <ChevronDown className="w-4 h-4 text-gray-400" /> : <ChevronRight className="rtl:-scale-x-100 w-4 h-4 text-gray-400" />}
        <CalendarClock className="w-4 h-4 text-gray-500" />
        <span className="text-sm font-medium text-gray-900">{israelDateTime(m.startsAt)}</span>
        <span className="text-xs text-gray-500">{tr("{durationMinutes} min{x}", { durationMinutes: m.durationMinutes, x: m.location ? ` · ${m.location}` : "" })}</span>
        <span className={`text-xs px-2 py-0.5 rounded-full ${STATE_STYLE[m.state]}`}>{tr(MEETING_STATE_LABEL[m.state])}</span>
        {m.rescheduleCount > 0 && (
          <span className="text-xs text-amber-700" title={tr("First planned for {firstStartsAt}", { firstStartsAt: israelDateTime(m.firstStartsAt) })}>
            {tr("moved {rescheduleCount}× (first: {firstStartsAt})", { rescheduleCount: m.rescheduleCount, firstStartsAt: israelDateTime(m.firstStartsAt) })}
          </span>
        )}
        {m.state === "Scheduled" && past && <span className="text-xs text-red-600 font-medium">{tr("time passed — sum it up")}</span>}
      </button>

      {open && (
        <div className="px-3 pb-3 space-y-3">
          <div className="flex flex-wrap gap-1 border-b border-gray-100 pb-2">
            {(["prep", "sumup"] as const).map((p) => (
              <button key={p} onClick={() => setPanel(p)}
                className={`px-2.5 py-1 text-xs rounded-md ${panel === p ? "bg-gray-800 text-surface" : "text-gray-600 hover:bg-gray-100"}`}>
                {p === "prep" ? tr("Before: preparation") : tr("After: summary")}
              </button>
            ))}
            {canEdit && m.state === "Scheduled" && (
              <>
                <button onClick={() => setPanel("move")} className={`px-2.5 py-1 text-xs rounded-md ${panel === "move" ? "bg-gray-800 text-surface" : "text-gray-600 hover:bg-gray-100"}`}>{tr("Move")}</button>
                <button onClick={() => setPanel("cancel")} className={`px-2.5 py-1 text-xs rounded-md ${panel === "cancel" ? "bg-gray-800 text-surface" : "text-gray-600 hover:bg-gray-100"}`}>{tr("Cancel / no-show")}</button>
              </>
            )}
            {m.state === "Held" && !prospect.doNotContact && (
              <button onClick={() => setPanel("proposal")} className={`px-2.5 py-1 text-xs rounded-md ${panel === "proposal" ? "bg-gray-800 text-surface" : "text-gray-600 hover:bg-gray-100"}`}>{tr("Proposal")}</button>
            )}
          </div>

          {panel === "prep" && (
            <div className="space-y-2">
              <div className="grid gap-2 sm:grid-cols-2">
                <div>
                  <label className={label}>{tr("Where")}</label>
                  <input className={input} readOnly={!canEdit} value={t.location ?? ""} onChange={(e) => set("location", e.target.value)} />
                </div>
                <div>
                  <label className={label}>{tr("Who takes part")}</label>
                  <input className={input} readOnly={!canEdit} value={t.participants ?? ""} onChange={(e) => set("participants", e.target.value)} />
                </div>
              </div>
              {area("goal", tr("Goal"), 2)}
              <div className="grid gap-2 lg:grid-cols-2">
                {area("facts", tr("Known for sure"), 7, { hint: tr("card, site check, log") })}
                {area("assumptions", tr("Assumptions to check"), 7, { hint: tr("guesses — ask, don't assume") })}
              </div>
              {area("intro", tr("Introduction"), 4, { dir: rtl, hint: tr("who I am, why we meet"), copy: true })}
              {area("questions", tr("Questions"), 9, { dir: rtl, hint: tr("add your own, one per line"), copy: true })}
              {area("offers", tr("What to offer"), 5, { hint: tr("from your price list") })}
              {canEdit && (
                <div className="flex flex-wrap items-center gap-2">
                  <button disabled={!dirty || busy !== null} onClick={() => run("save", () => prospectsService.saveMeeting(prospect.id, m.id, t))}
                    className={`${btn} border-indigo-600 bg-indigo-600 text-white hover:bg-indigo-700`}>
                    {busy === "save" && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Save preparation")}
                  </button>
                  <span className="text-xs text-gray-500 inline-flex items-center gap-1"><RefreshCw className="w-3 h-3" /> {tr("Redraft in:")}</span>
                  {LANGS.map(([l, title]) => (
                    <button key={l} disabled={busy !== null} onClick={() => redraft(l)}
                      className={`px-2 py-1 text-xs rounded-md ${t.language === l ? "bg-indigo-50 text-indigo-700" : "text-gray-600 hover:bg-gray-100"}`}
                      title={tr("Replaces the texts with a fresh draft from the card (not saved until you press Save)")}>{title}</button>
                  ))}
                  {dirty && <span className="text-xs text-amber-700">{tr("Not saved")}</span>}
                </div>
              )}
            </div>
          )}

          {panel === "move" && (
            <div className="grid gap-2 sm:grid-cols-3 items-end">
              <div>
                <label className={label}>{tr("New time")}</label>
                <input type="datetime-local" className={input} value={move.at} onChange={(e) => setMove({ ...move, at: e.target.value })} />
              </div>
              <div>
                <label className={label}>{tr("Why (optional)")}</label>
                <input className={input} value={move.reason} onChange={(e) => setMove({ ...move, reason: e.target.value })} placeholder={tr("They asked to move it")} />
              </div>
              <button disabled={busy !== null} onClick={() => run("move", () => prospectsService.moveMeeting(prospect.id, m.id, move.at, move.reason.trim() || undefined), () => setPanel("prep"))}
                className={`${btn} border-indigo-600 bg-indigo-600 text-white hover:bg-indigo-700 justify-center`}>
                {busy === "move" && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Move")}
              </button>
              <p className="sm:col-span-3 text-xs text-gray-500">{tr("The first date stays on the meeting, and the move is written to the log.")}</p>
            </div>
          )}

          {panel === "cancel" && (
            <div className="space-y-2">
              <div className="flex gap-3 text-sm">
                <label className="inline-flex items-center gap-1.5"><input type="radio" checked={!cancel.noShow} onChange={() => setCancel({ ...cancel, noShow: false })} /> {tr("Cancelled")}</label>
                <label className="inline-flex items-center gap-1.5"><input type="radio" checked={cancel.noShow} onChange={() => setCancel({ ...cancel, noShow: true })} /> {tr("They did not come")}</label>
              </div>
              <input className={input} placeholder={tr("Reason (optional)")} value={cancel.reason} onChange={(e) => setCancel({ ...cancel, reason: e.target.value })} />
              <button disabled={busy !== null} onClick={() => run("cancel", () => prospectsService.cancelMeeting(prospect.id, m.id, cancel.noShow, cancel.reason.trim() || undefined))}
                className={`${btn} border-gray-300 text-gray-700 hover:bg-gray-50`}>
                {busy === "cancel" && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Confirm")}
              </button>
              <p className="text-xs text-gray-500">{tr("A follow-up for tomorrow is planned, to arrange another time.")}</p>
            </div>
          )}

          {panel === "sumup" && (
            m.state === "Cancelled" || m.state === "NoShow" ? (
              <p className="text-sm text-gray-500">{tr("This meeting did not take place.")}</p>
            ) : m.state === "Scheduled" && !past ? (
              <p className="text-sm text-gray-500">{tr("Sum it up after the meeting ({startsAt}).", { startsAt: israelDateTime(m.startsAt) })}</p>
            ) : (
              <div className="space-y-2">
                {area("summary", tr("Summary (תמצית) *"), 4, { hint: tr("what you discussed, what they need, their answers") })}
                <div className="grid gap-2 lg:grid-cols-2">
                  {area("agreements", tr("What we agreed"), 3)}
                  {area("openQuestions", tr("Open questions"), 3)}
                </div>
                {area("impressions", tr("Personal impressions"), 2, { hint: tr("interest, doubts — never changes the score") })}
                <div className="grid gap-2 sm:grid-cols-3 items-end">
                  <div className="sm:col-span-2">
                    <label className={label}>{tr("Next step *")}</label>
                    <input className={input} disabled={next.none || !canEdit} value={next.step} onChange={(e) => setNext({ ...next, step: e.target.value })}
                      placeholder={tr("Send a proposal, call back, show a demo…")} />
                  </div>
                  <div>
                    <label className={label}>{tr("By (Israel time) *")}</label>
                    <input type="datetime-local" className={input} disabled={next.none || !canEdit} value={next.at} onChange={(e) => setNext({ ...next, at: e.target.value })} />
                  </div>
                </div>
                {canEdit && (
                  <>
                    <label className="inline-flex items-center gap-1.5 text-xs text-gray-600">
                      <input type="checkbox" checked={next.none} onChange={(e) => setNext({ ...next, none: e.target.checked })} />
                      {tr("No next step (they declined)")}
                    </label>
                    <div className="flex flex-wrap items-center gap-2">
                      <button disabled={busy !== null} onClick={() => run("held", () => prospectsService.meetingHeld(prospect.id, m.id, {
                        summary: t.summary, agreements: t.agreements, openQuestions: t.openQuestions, impressions: t.impressions,
                        nextStep: next.none ? null : next.step, nextStepAtLocal: next.none ? null : next.at, noNextStep: next.none,
                      }))} className={`${btn} border-emerald-600 bg-emerald-600 text-white hover:bg-emerald-700`}>
                        {busy === "held" && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
                        {m.state === "Held" ? tr("Save the summary") : tr("The meeting took place — save")}
                      </button>
                      <span className="text-xs text-gray-500">{tr("The next step becomes a task in Tasks and the business's next contact.")}</span>
                    </div>
                  </>
                )}
                {m.heldAt && <p className="text-xs text-gray-400">{tr("Summed up {heldAt}{x}", { heldAt: israelDate(m.heldAt), x: m.nextStepTaskId ? ` · ${tr("task created")}` : "" })}</p>}
              </div>
            )
          )}

          {panel === "proposal" && (
            <div className="space-y-2">
              <div className="flex flex-wrap items-center gap-1">
                <FileText className="w-4 h-4 text-gray-500" />
                <span className="text-xs text-gray-600 me-1">{tr("Draft a written proposal from the agreements and offers:")}</span>
                {LANGS.map(([l, title]) => (
                  <button key={l} disabled={busy !== null}
                    onClick={async () => {
                      setBusy("proposal");
                      setError("");
                      try { setProposal({ text: await prospectsService.proposal(prospect.id, m.id, l), lang: l }); setCopied(""); }
                      catch (e) { setError(apiError(e, tr("Could not draft the proposal."))); }
                      finally { setBusy(null); }
                    }}
                    className={`px-2 py-1 text-xs rounded-md ${proposal?.lang === l ? "bg-indigo-600 text-white" : "text-gray-600 hover:bg-gray-100"}`}>{title}</button>
                ))}
                {busy === "proposal" && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
              </div>
              {proposal && (
                <>
                  <textarea rows={12} dir={proposal.lang === "he" ? "rtl" : "ltr"} className={input} value={proposal.text}
                    onChange={(e) => setProposal({ ...proposal, text: e.target.value })} />
                  <div className="flex items-center gap-2">
                    <button onClick={() => copy("proposal", proposal.text)} className={`${btn} border-gray-200 text-gray-700 hover:bg-gray-50`}>
                      <Copy className="w-3.5 h-3.5" /> {copied === "proposal" ? tr("Copied") : tr("Copy")}
                    </button>
                    <span className="text-xs text-gray-500">{tr("Read it, adjust the prices, send it yourself.")}</span>
                  </div>
                </>
              )}
            </div>
          )}

          {error && <p className="text-sm text-red-700">{error}</p>}
        </div>
      )}
    </div>
  );
}

function textsOf(m: Meeting): MeetingTexts {
  return {
    durationMinutes: m.durationMinutes, location: m.location ?? "", participants: m.participants ?? "", language: m.language,
    goal: m.goal ?? "", facts: m.facts ?? "", assumptions: m.assumptions ?? "", intro: m.intro ?? "", questions: m.questions ?? "",
    offers: m.offers ?? "", summary: m.summary ?? "", agreements: m.agreements ?? "", openQuestions: m.openQuestions ?? "", impressions: m.impressions ?? "",
  };
}
