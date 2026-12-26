"use client";

import { useState } from "react";
import { AlertTriangle, Check, Copy, ExternalLink, Loader2, Sparkles, Wrench } from "lucide-react";
import { ltr, locale, msg, tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { findWorkService, MAX_FULL_TEXT, type JobAnalysis, type JobLead } from "@/services/findWork.service";
import { apiError } from "@/services/projects.service";
import { ClientLetterSection } from "./ClientLetterSection";

export const VERDICT: Record<JobAnalysis["verdict"], { label: string; style: string }> = {
  take: { label: msg("Worth applying"), style: "bg-emerald-100 text-emerald-800" },
  careful: { label: msg("Only with conditions"), style: "bg-amber-100 text-amber-800" },
  skip: { label: msg("Better skip"), style: "bg-red-100 text-red-700" },
};

/** The fair price against the client's budget, as the CRM compared them (not the model). */
const BUDGET_FIT: Record<NonNullable<JobAnalysis["budgetFit"]>, { label: (gap: number | null) => string; style: string }> = {
  within: { label: () => tr("within the client's budget"), style: "bg-emerald-50 text-emerald-700" },
  above: { label: (gap) => tr("above the client's budget{x}", { x: gap ? ` ${tr("by {gap}%", { gap })}` : "" }), style: "bg-red-50 text-red-700" },
  below: { label: (gap) => tr("below the client's budget{x}", { x: gap ? ` ${tr("by {gap}%", { gap })}` : "" }), style: "bg-sky-50 text-sky-700" },
};

const LEVEL: Record<NonNullable<JobAnalysis["level"]>, { label: string; style: string }> = {
  junior: { label: msg("Junior"), style: "bg-emerald-100 text-emerald-800" },
  middle: { label: msg("Middle"), style: "bg-sky-100 text-sky-800" },
  senior: { label: msg("Senior"), style: "bg-violet-100 text-violet-800" },
};

/** Higher is better for realism, worse for conflict risk. */
function meterStyle(value: number, goodWhenHigh: boolean) {
  const good = goodWhenHigh ? value : 100 - value;
  if (good >= 70) return "bg-emerald-500";
  if (good >= 40) return "bg-amber-500";
  return "bg-red-500";
}

function Meter({ label, value, goodWhenHigh, hint }: { label: string; value: number; goodWhenHigh: boolean; hint: string }) {
  return (
    <div title={hint}>
      <div className="flex justify-between text-xs text-gray-600">
        <span>{label}</span><span className="font-semibold text-gray-900">{value}/100</span>
      </div>
      <div className="h-1.5 bg-gray-100 rounded-full mt-1">
        <div className={`h-1.5 rounded-full ${meterStyle(value, goodWhenHigh)}`} style={{ width: `${value}%` }} />
      </div>
    </div>
  );
}

/** The model's text may be Hebrew: dir="auto" lays each item out by its own language. */
function List({ title, items, tone }: { title: string; items?: string[] | null; tone?: "warn" }) {
  if (!items || items.length === 0) return null;
  return (
    <div>
      <p className={`text-xs font-medium ${tone === "warn" ? "text-red-700" : "text-gray-600"}`}>{title}</p>
      <ul dir="auto" className="mt-1 space-y-0.5 text-sm text-gray-800 list-disc ps-5">
        {items.map((x, i) => <li key={i}>{x}</li>)}
      </ul>
    </div>
  );
}

/**
 * "Check the order": the text the CRM already has is in the field at once (the whole description from a platform's API
 * or feed, or only its start from an email); for an email the user pastes the full text from the page, which the CRM
 * does not read itself. The text can be copied with one click. Then a language model reads it.
 */
export function AnalysisPanel({ lead, canEdit, onUpdated }: {
  lead: JobLead;
  canEdit: boolean;
  onUpdated: (lead: JobLead) => void;
}) {
  useLang();
  const known = (lead.description ?? "").trim();
  const [text, setText] = useState(lead.fullText ?? known);
  const [busy, setBusy] = useState(false);
  const [copied, setCopied] = useState(false);
  const [error, setError] = useState("");
  const a = lead.analysis;
  // The field still holds the CRM's own text: the server is told so (and whether it is whole), nothing is saved as pasted
  const unchanged = !lead.fullText && text.trim() === known;

  async function analyze() {
    setBusy(true);
    setError("");
    try {
      onUpdated(await findWorkService.analyze(lead.id, unchanged ? "" : text.trim()));
    } catch (e) {
      setError(apiError(e, tr("The order check failed.")));
    } finally {
      setBusy(false);
    }
  }

  async function copy() {
    try {
      await navigator.clipboard.writeText(text);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      setError(tr("Could not copy: select the text and copy it by hand."));
    }
  }

  const source = lead.fullText
    ? { text: tr("The text you pasted from the listing's page."), tone: "text-gray-500" }
    : !known
      ? { text: tr("The CRM has no text of this listing: open the listing, copy everything from the title to the end and paste it here."), tone: "text-amber-700" }
      : lead.descriptionIsFull
        ? { text: tr("The whole description from {source}'s own feed: nothing to paste. Add anything the page shows besides it (client, proposals) if you like.", { source: lead.source }), tone: "text-emerald-700" }
        : { text: tr("Only the start of the listing, from the {source} email. For a sure check open the listing, copy everything from the title to the end and paste it here instead.", { source: lead.source }), tone: "text-amber-700" };

  return (
    <div className="mt-3 border-t border-gray-100 pt-3 space-y-3">
      {canEdit && (
        <div className="space-y-2">
          <label className="block text-xs font-medium text-gray-600" htmlFor={`full-${lead.id}`}>{tr("Listing text")}</label>
          <p className={`text-xs ${source.tone}`}>{source.text}</p>
          <textarea id={`full-${lead.id}`} rows={6} value={text} maxLength={MAX_FULL_TEXT}
            onChange={(e) => setText(e.target.value)} dir="auto"
            placeholder={tr("Paste the full job text from the platform page…")}
            className="w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500" />
          <div className="flex flex-wrap items-center gap-2">
            <button onClick={analyze} disabled={busy}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg bg-violet-600 text-white hover:bg-violet-700 disabled:opacity-60">
              {busy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Sparkles className="w-3.5 h-3.5" />}
              {busy ? tr("Checking… (up to a minute)") : a ? tr("Check again") : tr("Analyze")}
            </button>
            <button type="button" onClick={copy} disabled={!text}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50 disabled:opacity-50">
              {copied ? <Check className="w-3.5 h-3.5 text-emerald-600" /> : <Copy className="w-3.5 h-3.5" />}
              {copied ? tr("Copied") : tr("Copy text")}
            </button>
            <a href={lead.url} target="_blank" rel="noopener noreferrer"
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50">
              <ExternalLink className="w-3.5 h-3.5" /> {tr("Open listing")}
            </a>
            <span className="text-xs text-gray-400">{text.length.toLocaleString(locale())} / {MAX_FULL_TEXT.toLocaleString(locale())}</span>
          </div>
          {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}
        </div>
      )}

      {a ? (
        <div className="bg-gray-50 rounded-lg p-3 space-y-3">
          <div className="flex flex-wrap items-center gap-2">
            <span className={`px-2 py-0.5 rounded-full text-xs font-semibold ${VERDICT[a.verdict].style}`}>{tr(VERDICT[a.verdict].label)}</span>
            {lead.analyzedAt && (
              <span className="text-xs text-gray-400">{tr("checked {x} · {model}", { x: new Date(lead.analyzedAt).toLocaleString(locale()), model: a.model })}</span>
            )}
          </div>
          {a.fallbackFrom && (
            <p className="text-xs text-amber-700">
              {tr("Answered by the fallback model: {fallbackFrom} did not answer{x}.", { fallbackFrom: a.fallbackFrom, x: a.fallbackReason ? ` (${trServer(a.fallbackReason)})` : "" })}
            </p>
          )}
          <div className="grid gap-3 sm:grid-cols-2">
            <Meter label={tr("Realism")} value={a.realism} goodWhenHigh hint={tr("Can the work be done well for this budget and time")} />
            <Meter label={tr("Conflict risk")} value={a.conflictRisk} goodWhenHigh={false} hint={tr("How likely a dispute with the client is")} />
          </div>
          {a.riskFactors && a.riskFactors.length > 0 && (
            <p className="text-xs text-gray-500">{tr("Conflict risk counted from: {riskFactors}", { riskFactors: a.riskFactors.join(" · ") })}</p>
          )}
          <p dir="auto" className="text-sm text-gray-900">{a.summary}</p>
          {a.fairPrice && (
            <p className="text-sm text-gray-700">
              <span className="text-xs font-medium text-gray-600">{tr("Fair price:")} </span><span dir="auto">{a.fairPrice}</span>
              {a.budgetFit && (
                <span className={`ms-2 px-1.5 py-0.5 rounded text-xs font-medium ${BUDGET_FIT[a.budgetFit].style}`}>
                  {BUDGET_FIT[a.budgetFit].label(a.budgetGap ?? null)}
                </span>
              )}
            </p>
          )}
          <DeveloperBrief a={a} />
          <List title={tr("Red flags")} items={a.redFlags} tone="warn" />
          {a.hiddenRequirements.length > 0 && (
            <div className="bg-amber-50 border border-amber-200 rounded-lg p-2">
              <p className="text-xs font-medium text-amber-800 flex items-center gap-1">
                <AlertTriangle className="w-3.5 h-3.5" /> {tr("Hidden requirements — the client checks these in the proposal")}
              </p>
              <ul dir="auto" className="mt-1 space-y-0.5 text-sm text-amber-900 list-disc ps-5">
                {a.hiddenRequirements.map((x, i) => <li key={i}>{x}</li>)}
              </ul>
            </div>
          )}
          {a.advice && <p className="text-sm text-gray-800"><span className="text-xs font-medium text-gray-600">{tr("Advice:")} </span><span dir="auto">{a.advice}</span></p>}
          <p className="text-xs text-gray-400">{tr("A model's opinion, not a fact: check the listing yourself before applying.")}</p>
        </div>
      ) : !canEdit && (
        <p className="text-sm text-gray-500">{tr("This listing has not been checked yet.")}</p>
      )}

      {canEdit && (a || lead.letter) && (
        <ClientLetterSection lead={lead} questions={a?.questions ?? []} onUpdated={onUpdated} />
      )}
    </div>
  );
}

/**
 * The task explained for the developer: what is asked, the stack, the level and the hours, samples of a similar
 * result (each with a web search to see real ones) and what to ask the client, so the order can be judged at once.
 */
function DeveloperBrief({ a }: { a: JobAnalysis }) {
  useLang();
  const hours = a.hoursMin && a.hoursMax ? tr("{x} h", { x: a.hoursMin === a.hoursMax ? a.hoursMin : ltr(`${a.hoursMin}–${a.hoursMax}`) }) : null;
  const hasBrief = a.brief || (a.stack && a.stack.length > 0) || a.level || hours;
  if (!hasBrief) {
    // No brief from the model (older check or a short answer): still show what to ask the client.
    return (
      <>
        <List title={tr("What the work really includes")} items={a.scope} />
        <List title={tr("Ask the client before bidding")} items={a.questions} />
      </>
    );
  }
  return (
    <div className="bg-white border border-gray-200 rounded-lg p-3 space-y-3">
      <p className="text-xs font-semibold text-gray-700 flex items-center gap-1">
        <Wrench className="w-3.5 h-3.5 text-violet-500" /> {tr("For the developer: what is asked")}
      </p>
      {a.brief && <p dir="auto" className="text-sm text-gray-900">{a.brief}</p>}
      <div className="flex flex-wrap items-center gap-2 text-sm">
        {a.level && (
          <span className={`px-2 py-0.5 rounded-full text-xs font-semibold ${LEVEL[a.level].style}`} title={a.levelReason ?? undefined}>
            {tr("{label} level", { label: tr(LEVEL[a.level].label) })}
          </span>
        )}
        {hours && <span className="text-gray-700">{tr("≈ {hours} of work", { hours })}</span>}
        {a.effectiveRate && <span className="text-xs text-gray-500">({a.effectiveRate})</span>}
      </div>
      {a.levelReason && <p dir="auto" className="text-xs text-gray-600">{a.levelReason}</p>}
      {a.stack && a.stack.length > 0 && (
        <div>
          <p className="text-xs font-medium text-gray-600">{tr("Stack")}</p>
          <div className="mt-1 flex flex-wrap gap-1.5">
            {a.stack.map((x, i) => <span key={i} dir="auto" className="px-2 py-0.5 rounded bg-gray-100 text-xs text-gray-800">{x}</span>)}
          </div>
        </div>
      )}
      <List title={tr("What to build and hand over")} items={a.scope} />
      {a.examples && a.examples.length > 0 && (
        <div>
          <p className="text-xs font-medium text-gray-600">{tr("Samples of a similar result")}</p>
          <ul className="mt-1 space-y-1 text-sm text-gray-800">
            {a.examples.map((x, i) => (
              <li key={i} className="flex flex-wrap items-center gap-x-2">
                <span dir="auto">{x.title}</span>
                <a href={`https://www.google.com/search?q=${encodeURIComponent(x.search)}`} target="_blank" rel="noopener noreferrer"
                  className="inline-flex items-center gap-0.5 text-xs text-indigo-600 hover:underline">
                  {tr("see examples")} <ExternalLink className="w-3 h-3" />
                </a>
              </li>
            ))}
          </ul>
        </div>
      )}
      <List title={tr("Ask the client before bidding")} items={a.questions} />
    </div>
  );
}
