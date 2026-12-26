"use client";

import { Check, Loader2, Scale, TriangleAlert, X } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import type { AnalysisPoint, Vacancy } from "@/services/vacancies.service";
import { moment } from "./shared";

export const VERDICT = {
  apply: { label: msg("Worth applying"), badge: "bg-emerald-100 text-emerald-800" },
  careful: { label: msg("Ask first"), badge: "bg-amber-100 text-amber-800" },
  skip: { label: msg("Better skip"), badge: "bg-red-100 text-red-700" },
} as const;

const RISKS: Record<string, string> = {
  paymentAsked: msg("You are asked to pay"), documentsBeforeHiring: msg("Passport, card or bank details before hiring"), commissionOnly: msg("Commission only, no fixed pay"),
  unpaidWork: msg("Unpaid work or test days"), employerHidden: msg("The employer is not named"), rush: msg("Pressure to decide at once"),
};

function Points({ title, items, good }: { title: string; items: AnalysisPoint[]; good: boolean }) {
  useLang();
  const Mark = good ? Check : X;
  return (
    <div className={`rounded-lg p-3 ${good ? "bg-emerald-50" : "bg-red-50"}`}>
      <h5 className={`text-xs font-semibold ${good ? "text-emerald-900" : "text-red-900"}`}>{title}</h5>
      {items.length === 0 ? <p className="mt-1 text-xs text-gray-600">{tr("Nothing found in the text.")}</p> : (
        <ul className="mt-1.5 space-y-2">
          {items.map((x) => (
            <li key={x.text} className="flex gap-2"><Mark aria-hidden className={`mt-0.5 h-3.5 w-3.5 shrink-0 ${good ? "text-emerald-700" : "text-red-700"}`} />
              <span className="min-w-0 break-words text-gray-900"><span dir="auto" className="block">{x.text}</span><q dir="auto" className="block text-xs text-gray-600">{x.quote}</q></span></li>
          ))}
        </ul>
      )}
    </div>
  );
}

function Lines({ title, items }: { title: string; items: string[] }) {
  if (items.length === 0) return null;
  return <div><h5 className="text-xs font-semibold text-gray-700">{title}</h5><ul dir="auto" className="mt-1 list-disc space-y-0.5 ps-5 text-gray-800">{items.map((x) => <li key={x}>{x}</li>)}</ul></div>;
}

/** Is it worth applying: strong and weak sides in an AI's opinion; the verdict is counted from the profile and the risks. */
export function AnalysisSection({ v, busy, working, onAnalyze }: { v: Vacancy; busy: boolean; working: boolean; onAnalyze: () => void }) {
  useLang();
  const a = v.analysis;
  return (
    <section className="space-y-3 rounded-lg border border-violet-200 p-3">
      <div className="flex flex-wrap items-center gap-2">
        <h4 className="text-xs font-semibold text-gray-800">{tr("Strong and weak sides")}</h4>
        {v.verdict && <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${VERDICT[v.verdict].badge}`}>{tr(VERDICT[v.verdict].label)}</span>}
        <button onClick={onAnalyze} disabled={busy} className="ms-auto inline-flex items-center gap-1 rounded-lg bg-violet-700 px-3 py-2 text-xs text-white hover:bg-violet-800 disabled:opacity-60">
          {working ? <Loader2 className="h-3.5 w-3.5 animate-spin" /> : <Scale className="h-3.5 w-3.5" />} {working ? tr("Analyzing…") : a.at ? tr("Analyze again") : tr("Analyze")}</button>
      </div>
      {!a.at ? <p className="text-xs text-gray-600">{tr("AI weighs the vacancy against your profile: what is good, what is doubtful, what to ask. It gets the vacancy’s text and what you look for, without your name, notes or CV.")}</p> : <>
        {a.risks.length > 0 && <p className="flex items-start gap-1.5 rounded-lg bg-red-100 p-2 text-red-900"><TriangleAlert className="mt-0.5 h-4 w-4 shrink-0" /> {a.risks.map((r) => tr(RISKS[r] ?? r)).join(" · ")}</p>}
        <p dir="auto" className="break-words text-gray-900">{a.summary}</p>
        <div className="grid gap-3 md:grid-cols-2">
          <Points good title={tr("Strong sides")} items={a.strengths} />
          <Points good={false} title={tr("Weak sides")} items={a.weaknesses} />
        </div>
        <div className="grid gap-3 md:grid-cols-2">
          <Lines title={tr("What suits you")} items={a.myStrengths} />
          <Lines title={tr("What you lack for it")} items={a.myGaps} />
        </div>
        <Lines title={tr("Asked, but your profile does not say if you have it")} items={a.notInProfile ?? []} />
        <Lines title={tr("The vacancy does not say")} items={a.missing} />
        {a.advice && <p dir="auto" className="break-words text-gray-900"><b className="text-xs font-semibold text-gray-700">{tr("Advice:")} </b>{a.advice}</p>}
        <p className="text-xs text-gray-500">{tr("An AI’s opinion, not a fact: {by}, {at}{x}. The label comes from your profile and the risks found.{x2}", { by: a.by, at: moment(a.at), x: a.profile ? `, ${tr("compared with “{profile}”", { profile: a.profile })}` : "", x2: a.leftOut > 0 ? ` ${tr("{leftOut} left out, as the text does not confirm them.", { leftOut: a.leftOut })}` : "" })}</p>
      </>}
    </section>
  );
}
