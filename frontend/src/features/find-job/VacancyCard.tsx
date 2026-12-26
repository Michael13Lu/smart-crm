"use client";

import { useEffect, useState } from "react";
import { ChevronDown, ExternalLink, Loader2, Pencil, Sparkles, Trash2, TriangleAlert } from "lucide-react";
import { locale, msg, tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type Fit, type JobCv, type Vacancy, type VacancyDetails, type VacancyFacts, type VacancyReading, type VacancyStatus } from "@/services/vacancies.service";
import { AnalysisSection, VERDICT } from "./AnalysisSection";
import { ApplicationSection } from "./ApplicationSection";
import { inputClass } from "./fields";
import { CHANCES, CHANNELS, CONTRACTS, CRITERIA, day, EMPLOYMENT, FIT, FORMATS, hours, label, languages, moment, pay, stageOf, STATUSES, today } from "./shared";
import { VacancyForm } from "./VacancyForm";

const isLink = (url?: string | null): url is string => !!url && /^https?:\/\//i.test(url);

/** One vacancy: the main facts at a glance; opened, everything known, why it fits or not, and its history. */
export function VacancyCard({ v, cvs, open, onToggle, onChanged }: { v: Vacancy; cvs: JobCv[]; open: boolean; onToggle: () => void; onChanged: (v?: Vacancy) => void }) {
  useLang();
  const f = v.facts;
  const a = v.application;
  const dates = [a.appliedOn && tr("applied {appliedOn}", { appliedOn: day(a.appliedOn) }), a.cvName && tr("CV: {cvName}", { cvName: a.cvName }), a.interviewAt && tr("interview {interviewAt}", { interviewAt: moment(a.interviewAt) }), stageOf(v) !== "Archive" && !a.appliedOn && f.deadline && tr("apply before {deadline}", { deadline: day(f.deadline) })].filter(Boolean);
  const late = f.nextStepOn && f.nextStepOn <= today();
  return (
    <article id={v.id} className={`rounded-xl border bg-white text-sm ${open ? "border-indigo-200" : "border-gray-100"}`}>
      <div className="flex items-start gap-3 p-4">
        <button onClick={onToggle} aria-expanded={open} className="min-w-0 flex-1 space-y-1.5 text-start">
          <span className="flex flex-wrap items-center gap-1.5">
            {v.fit && <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${FIT[v.fit.group].badge}`}>{tr(FIT[v.fit.group].label)}{v.fit.score != null ? ` · ${v.fit.score}%` : ""}</span>}
            <span className="rounded-full bg-gray-100 px-2 py-0.5 text-xs text-gray-700">{label(STATUSES, v.status)}</span>
            {v.verdict && <span title={tr("AI analysis")} className={`rounded-full px-2 py-0.5 text-xs ${VERDICT[v.verdict].badge}`}>{tr("AI: {label}", { label: tr(VERDICT[v.verdict].label) })}</span>}
            {f.closed && <span className="rounded-full bg-gray-200 px-2 py-0.5 text-xs text-gray-700">{tr("No longer open")}</span>}
            {v.readWanted && <span className="rounded-full bg-violet-50 px-2 py-0.5 text-xs text-violet-800">{tr("Waits for AI to read it")}</span>}
            {f.warnings && <span className="inline-flex items-center gap-1 text-xs text-red-700"><TriangleAlert className="h-3.5 w-3.5" /> {tr("Be careful")}</span>}
          </span>
          <span dir="auto" className="block break-words font-semibold text-gray-900">{f.title}</span>
          <span className="block break-words text-xs text-gray-600">
            {[f.company, f.format && label(FORMATS, f.format), f.city, pay(f) ?? tr("pay not stated"), hours(f) ?? tr("hours not stated")].filter(Boolean).join(" · ")}
          </span>
          <span className="block text-xs text-gray-500">{[f.source, f.postedOn ? tr("published {postedOn}", { postedOn: day(f.postedOn) }) : tr("added {createdAt}", { createdAt: day(v.createdAt) }), tr("by {addedBy}", { addedBy: v.addedBy })].filter(Boolean).join(" · ")}</span>
          {v.fit?.recommended && v.fit.chances.length > 0 && <span className="block text-xs text-emerald-800">{tr("For you: {chances}", { chances: v.fit.chances.map((k) => label(CHANCES, k).toLowerCase()).join(", ") })}</span>}
          {dates.length > 0 && <span dir="auto" className="block break-words text-xs text-gray-700">{dates.join(" · ")}</span>}
          {f.nextStep && <span dir="auto" className={`block text-xs ${late ? "text-red-700" : "text-indigo-700"}`}>{f.nextStep}{f.nextStepOn ? `, ${day(f.nextStepOn)}` : ""}</span>}
        </button>
        {isLink(f.url) && <a href={f.url} target="_blank" rel="noopener noreferrer" aria-label={tr("Open the vacancy {title}", { title: f.title })} title={tr("Open the vacancy")} className="rounded-lg p-2 text-indigo-600 hover:bg-indigo-50"><ExternalLink className="h-4 w-4" /></a>}
        <ChevronDown aria-hidden className={`mt-2 h-4 w-4 shrink-0 text-gray-400 ${open ? "rotate-180" : ""}`} />
      </div>
      {open && <Details id={v.id} cvs={cvs} onChanged={onChanged} />}
    </article>
  );
}

function Details({ id, cvs, onChanged }: { id: string; cvs: JobCv[]; onChanged: (v?: Vacancy) => void }) {
  useLang();
  const [d, setD] = useState<VacancyDetails | null>(null);
  const [editing, setEditing] = useState(false);
  const [comment, setComment] = useState("");
  const [busy, setBusy] = useState(false);
  const [reading, setReading] = useState(false);
  const [analyzing, setAnalyzing] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => { vacanciesService.get(id).then(setD).catch((e) => setError(apiError(e, tr("Could not load the vacancy.")))); }, [id]);

  async function run(action: () => Promise<VacancyDetails>) {
    setBusy(true);
    setError("");
    try { const next = await action(); setD(next); onChanged(next.vacancy); return true; }
    catch (e) { setError(apiError(e, tr("Could not save."))); return false; }
    finally { setBusy(false); }
  }
  async function read() {
    setReading(true);
    await run(() => vacanciesService.read(id));
    setReading(false);
  }
  async function analyze() {
    setAnalyzing(true);
    await run(() => vacanciesService.analyze(id));
    setAnalyzing(false);
  }
  async function remove() {
    if (!window.confirm(tr("Delete this vacancy with its history? An assistant may then bring it again. To hide it for good, choose “Not for me”."))) return;
    try { await vacanciesService.remove(id); onChanged(); } catch (e) { setError(apiError(e, tr("Could not delete."))); }
  }

  const problem = error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>;
  if (!d) return <div className="border-t border-gray-100 p-4">{problem || <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}</div>;
  if (editing) return (
    <div className="space-y-3 border-t border-gray-100 p-3">{problem}
      <VacancyForm initial={d.vacancy.facts} busy={busy} onCancel={() => { setEditing(false); setError(""); }} onSave={async (f) => { if (await run(() => vacanciesService.update(id, f))) setEditing(false); }} />
    </div>
  );
  const f = d.vacancy.facts;
  return (
    <div className="space-y-4 border-t border-gray-100 p-4">
      {problem}
      <div className="flex flex-wrap items-end gap-2">
        <label className="text-xs text-gray-600">{tr("Status")}
          <select disabled={busy} value={d.vacancy.status} onChange={(e) => run(() => vacanciesService.setStatus(id, e.target.value as VacancyStatus))} className={inputClass}>
            {STATUSES.map(([k, text]) => <option key={k} value={k}>{tr(text)}</option>)}
          </select>
        </label>
        <span className="ms-auto flex flex-wrap gap-1">
          <button onClick={read} disabled={busy} title={tr("AI translates the vacancy and fills in what its text states. What is known already does not change.")} className="inline-flex items-center gap-1 rounded-lg border border-violet-200 px-3 py-2 text-xs text-violet-800 hover:bg-violet-50 disabled:opacity-60">
            {reading ? <Loader2 className="h-3.5 w-3.5 animate-spin" /> : <Sparkles className="h-3.5 w-3.5" />} {reading ? tr("Reading…") : d.vacancy.reading.at ? tr("Read again") : tr("Read with AI")}</button>
          <button onClick={() => setEditing(true)} className="inline-flex items-center gap-1 rounded-lg border border-gray-200 px-3 py-2 text-xs text-gray-700 hover:bg-gray-50"><Pencil className="h-3.5 w-3.5" /> {tr("Edit")}</button>
          <button onClick={remove} aria-label={tr("Delete the vacancy")} className="rounded-lg p-2 text-gray-500 hover:bg-gray-100 hover:text-red-600"><Trash2 className="h-4 w-4" /></button>
        </span>
      </div>
      <ApplicationSection v={d.vacancy} cvs={cvs} busy={busy} onSave={(a, applied) => run(() => vacanciesService.saveApplication(id, a, applied))} onError={(e) => setError(apiError(e, tr("Could not do it.")))} />
      <AnalysisSection v={d.vacancy} busy={busy} working={analyzing} onAnalyze={analyze} />
      <div className="grid gap-4 lg:grid-cols-2">
        <div className="space-y-4">{d.fits.length === 0 ? <p className="text-xs text-gray-600">{tr("Add a search profile to see whether it fits you.")}</p> : d.fits.map((x) => <FitTable key={x.profileId} fit={x} />)}</div>
        <Facts f={f} reading={d.vacancy.reading} />
      </div>
      {[[tr("Questions to the employer"), f.questions], [tr("What is asked"), f.requirements], [tr("Translation"), f.translation], [tr("Text of the vacancy"), f.description]].map(([name, text]) => text && (
        <section key={name}><h4 className="text-xs font-semibold text-gray-700">{name}</h4><p dir="auto" className="mt-1 whitespace-pre-line break-words text-gray-800">{text}</p></section>
      ))}
      <section className="space-y-2">
        <h4 className="text-xs font-semibold text-gray-700">{tr("History")}</h4>
        <form onSubmit={async (e) => { e.preventDefault(); if (await run(() => vacanciesService.comment(id, comment))) setComment(""); }} className="flex gap-2">
          <input dir="auto" aria-label={tr("Comment")} placeholder={tr("Write a comment")} value={comment} onChange={(e) => setComment(e.target.value)} className={inputClass.replace("mt-1 ", "")} />
          <button disabled={busy || !comment.trim()} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Add")}</button>
        </form>
        <ul className="space-y-1.5">
          {d.history.map((h) => (
            <li key={h.id} className="break-words text-xs text-gray-700" dir="auto">
              <span className="text-gray-500">{new Date(h.createdAt).toLocaleString(locale(), { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" })} · {h.author}{h.byUser ? "" : ` ${tr("(assistant)")}`}: </span>
              {h.kind === "Added" ? tr("added") : h.kind === "Changed" ? tr("changed: {text}", { text: trServer(h.text, ", ") }) : h.kind === "Status" ? tr("status {text}", { text: trServer(h.text) }) : <span className="whitespace-pre-line text-gray-900">{h.text}</span>}
            </li>
          ))}
        </ul>
      </section>
    </div>
  );
}

const ANSWER = { Yes: ["✓", "text-emerald-700", msg("matches")], No: ["✕", "text-red-700", msg("does not match")], Unknown: ["?", "text-amber-700", msg("not known")] } as const;

function FitTable({ fit }: { fit: Fit }) {
  useLang();
  const order = { No: 0, Unknown: 1, Yes: 2 };
  return (
    <section className="rounded-lg border border-gray-100 p-3">
      <h4 className="flex flex-wrap items-center gap-2 text-xs font-semibold text-gray-800"><span dir="auto">{fit.profileName}</span>
        <span className={`rounded-full px-2 py-0.5 font-medium ${FIT[fit.group].badge}`}>{tr(FIT[fit.group].label)}</span></h4>
      {fit.score != null && <p className="mt-1 text-xs text-gray-600">{tr("{score}% confirmed to match. The vacancy states {known}% of what matters to you.", { score: fit.score, known: fit.known })}</p>}
      {fit.excluded && <p className="mt-1 text-xs text-red-700">{tr("Has a word you ruled out: {excluded}", { excluded: fit.excluded })}</p>}
      <ul className="mt-2 space-y-1">
        {[...fit.checks].sort((a, b) => order[a.answer] - order[b.answer]).map((c) => {
          const [mark, color, words] = ANSWER[c.answer];
          return <li key={c.criterion} className="flex gap-2 text-xs"><span role="img" aria-label={tr(words)} className={`w-3 shrink-0 font-bold ${color}`}>{mark}</span>
            <span className="min-w-0 break-words text-gray-700"><b className="font-medium text-gray-900">{label(CRITERIA, c.criterion)}</b>{c.level === "Required" ? ` ${tr("(must match)")}` : ""}: {trServer(c.detail)}</span></li>;
        })}
      </ul>
    </section>
  );
}

/** The name of a fact by its key: the line of the table it belongs to, or the key itself in words. */
const factName = (key: string) => {
  const row = Object.keys(FROM).find((r) => FROM[r].includes(key as keyof VacancyFacts));
  return (row ? tr(row) : key.replace(/[A-Z]/g, (c) => ` ${c}`)).toLowerCase();
};

/** Which facts make up a line of the table. */
const FROM: Record<string, (keyof VacancyFacts)[]> = {
  Pay: ["salaryFrom", "salaryTo", "currency", "salaryPer"], Hours: ["schedule", "flexibleHours", "workDays", "workFrom", "workTo", "workTimeZone", "hoursPerWeek"], Format: ["format"], "Open to my country": ["fromMyCountry"],
  Languages: ["languages"], Employment: ["employment"], "Hired as": ["contract"], Place: ["city", "employerCountry"], Profession: ["occupation"], Industry: ["industry"], Skills: ["skills"], Experience: ["experienceYears", "experienceIn", "experienceOptional"], "They teach the job": ["training"], "Talks to customers by": ["channels"],
  Degree: ["degreeRequired"], "Training in the office": ["officeTraining"], "I have to pay": ["paidAccess"], Contacts: ["contacts"], "Apply before": ["deadline"], "Be careful about": ["warnings"],
};

function Facts({ f, reading }: { f: VacancyFacts; reading: VacancyReading }) {
  useLang();
  const yes = (b?: boolean | null) => (b == null ? null : b ? tr("yes") : tr("no"));
  const rows: [string, string | null | undefined][] = [
    [msg("Pay"), pay(f)], [msg("Hours"), hours(f)], [msg("Format"), label(FORMATS, f.format)], [msg("Open to my country"), yes(f.fromMyCountry)], [msg("Languages"), languages(f.languages)],
    [msg("Employment"), label(EMPLOYMENT, f.employment)], [msg("Hired as"), label(CONTRACTS, f.contract)], [msg("Place"), [f.city, f.employerCountry].filter(Boolean).join(", ")], [msg("Profession"), f.occupation], [msg("Industry"), f.industry],
    [msg("Skills"), f.skills?.join(", ")], [msg("Experience"), f.experienceYears == null ? null : f.experienceYears === 0 ? tr("not needed") : `${tr("{n} year|{n} years", { n: f.experienceYears })}${f.experienceIn ? ` · ${f.experienceIn}` : ""}${f.experienceOptional ? `, ${tr("an advantage only")}` : ""}`], [msg("They teach the job"), yes(f.training)], [msg("Talks to customers by"), f.channels?.map((k) => label(CHANNELS, k).toLowerCase()).join(", ")], [msg("Degree"), f.degreeRequired == null ? null : f.degreeRequired ? tr("required") : tr("not needed")],
    [msg("Training in the office"), yes(f.officeTraining)], [msg("I have to pay"), yes(f.paidAccess)], [msg("Contacts"), f.contacts], [msg("Apply before"), day(f.deadline)], [msg("Seen open"), day(f.checkedOn)], [msg("Be careful about"), f.warnings],
  ];
  /** The words of the vacancy a line was read from; null when the line is not from the AI. */
  const words = (row: string) => {
    const found = (FROM[row] ?? []).map((k) => reading.quotes[k]).filter((q) => q !== undefined);
    if (found.length === 0) return null;
    const parts = [...new Set(found.filter((q): q is string => !!q))];
    if (row === "Open to my country" && parts.length === 0) return tr("the vacancy is in Hebrew");
    // "₪" says nothing more beside "45 ₪ an hour"
    return parts.filter((q) => !parts.some((other) => other !== q && other.includes(q))).map((q) => `“${q}”`).join(" … ");
  };
  const known = rows.filter(([, v]) => v);
  const unknown = rows.slice(0, 5).filter(([, v]) => !v).map(([k]) => tr(k).toLowerCase());
  return (
    <div className="space-y-2">
      <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-xs">
        {known.map(([k, v]) => <div key={k} className="contents"><dt className="text-gray-500">{tr(k)}</dt><dd dir="auto" className="min-w-0 break-words text-gray-900">{v}{words(k) != null && <span className="block text-violet-800">{tr("AI{x}", { x: words(k) ? `: ${words(k)}` : "" })}</span>}</dd></div>)}
      </dl>
      {reading.at && <p className="text-xs text-gray-500">{tr("Read by {by}, {at}. Lines marked AI show the words of the vacancy they come from.{x}", { by: reading.by, at: moment(reading.at), x: reading.leftOut?.length ? ` ${tr("Left out, as the text does not confirm it: {leftOut}.", { leftOut: reading.leftOut.map(factName).join(", ") })}` : "" })}</p>}
      {!reading.at && reading.problem && <p className="text-xs text-red-700">{tr("AI could not read it: {problem}.", { problem: reading.problem })}</p>}
      {unknown.length > 0 && <p className="text-xs text-amber-800">{tr("Not stated: {unknown}.", { unknown: unknown.join(", ") })}</p>}
    </div>
  );
}
