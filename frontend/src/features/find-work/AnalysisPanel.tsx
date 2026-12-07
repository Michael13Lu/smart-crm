"use client";

import { useState } from "react";
import { AlertTriangle, ExternalLink, Loader2, Sparkles, Wrench } from "lucide-react";
import { findWorkService, MAX_FULL_TEXT, type JobAnalysis, type JobLead } from "@/services/findWork.service";
import { apiError } from "@/services/projects.service";

export const VERDICT: Record<JobAnalysis["verdict"], { label: string; style: string }> = {
  take: { label: "Worth applying", style: "bg-emerald-100 text-emerald-800" },
  careful: { label: "Only with conditions", style: "bg-amber-100 text-amber-800" },
  skip: { label: "Better skip", style: "bg-red-100 text-red-700" },
};

/** The fair price against the client's budget, as the CRM compared them (not the model). */
const BUDGET_FIT: Record<NonNullable<JobAnalysis["budgetFit"]>, { label: (gap: number | null) => string; style: string }> = {
  within: { label: () => "within the client's budget", style: "bg-emerald-50 text-emerald-700" },
  above: { label: (gap) => `above the client's budget${gap ? ` by ${gap}%` : ""}`, style: "bg-red-50 text-red-700" },
  below: { label: (gap) => `below the client's budget${gap ? ` by ${gap}%` : ""}`, style: "bg-sky-50 text-sky-700" },
};

const LEVEL: Record<NonNullable<JobAnalysis["level"]>, { label: string; style: string }> = {
  junior: { label: "Junior", style: "bg-emerald-100 text-emerald-800" },
  middle: { label: "Middle", style: "bg-sky-100 text-sky-800" },
  senior: { label: "Senior", style: "bg-violet-100 text-violet-800" },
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
 * "Check the order": the full listing text is pasted from the platform page (we do not read the pages),
 * then a language model judges how realistic the order is and how likely a conflict is.
 */
export function AnalysisPanel({ lead, canEdit, onUpdated }: {
  lead: JobLead;
  canEdit: boolean;
  onUpdated: (lead: JobLead) => void;
}) {
  const [text, setText] = useState(lead.fullText ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const a = lead.analysis;

  async function analyze() {
    setBusy(true);
    setError("");
    try {
      onUpdated(await findWorkService.analyze(lead.id, text.trim()));
    } catch (e) {
      setError(apiError(e, "The order check failed."));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mt-3 border-t border-gray-100 pt-3 space-y-3">
      {canEdit && (
        <div className="space-y-2">
          <label className="block text-xs font-medium text-gray-600" htmlFor={`full-${lead.id}`}>
            Full listing text — open the listing, copy everything from the title to the end (budget, client, proposals count)
            and paste it here. Without it only the start of the text from the alert is checked.
          </label>
          <textarea id={`full-${lead.id}`} rows={6} value={text} maxLength={MAX_FULL_TEXT}
            onChange={(e) => setText(e.target.value)}
            placeholder="Paste the full job text from the platform page…"
            className="w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500" />
          <div className="flex items-center gap-3">
            <button onClick={analyze} disabled={busy}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg bg-violet-600 text-white hover:bg-violet-700 disabled:opacity-60">
              {busy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Sparkles className="w-3.5 h-3.5" />}
              {busy ? "Checking… (up to a minute)" : a ? "Check again" : "Analyze"}
            </button>
            <span className="text-xs text-gray-400">{text.length.toLocaleString()} / {MAX_FULL_TEXT.toLocaleString()}</span>
          </div>
          {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}
        </div>
      )}

      {a ? (
        <div className="bg-gray-50 rounded-lg p-3 space-y-3">
          <div className="flex flex-wrap items-center gap-2">
            <span className={`px-2 py-0.5 rounded-full text-xs font-semibold ${VERDICT[a.verdict].style}`}>{VERDICT[a.verdict].label}</span>
            {lead.analyzedAt && (
              <span className="text-xs text-gray-400">checked {new Date(lead.analyzedAt).toLocaleString()} · {a.model}</span>
            )}
          </div>
          {a.fallbackFrom && (
            <p className="text-xs text-amber-700">
              Answered by the fallback model: {a.fallbackFrom} did not answer{a.fallbackReason ? ` (${a.fallbackReason})` : ""}.
            </p>
          )}
          <div className="grid gap-3 sm:grid-cols-2">
            <Meter label="Realism" value={a.realism} goodWhenHigh hint="Can the work be done well for this budget and time" />
            <Meter label="Conflict risk" value={a.conflictRisk} goodWhenHigh={false} hint="How likely a dispute with the client is" />
          </div>
          {a.riskFactors && a.riskFactors.length > 0 && (
            <p className="text-xs text-gray-500">Conflict risk counted from: {a.riskFactors.join(" · ")}</p>
          )}
          <p dir="auto" className="text-sm text-gray-900">{a.summary}</p>
          {a.fairPrice && (
            <p className="text-sm text-gray-700">
              <span className="text-xs font-medium text-gray-600">Fair price: </span><span dir="auto">{a.fairPrice}</span>
              {a.budgetFit && (
                <span className={`ml-2 px-1.5 py-0.5 rounded text-xs font-medium ${BUDGET_FIT[a.budgetFit].style}`}>
                  {BUDGET_FIT[a.budgetFit].label(a.budgetGap ?? null)}
                </span>
              )}
            </p>
          )}
          <DeveloperBrief a={a} />
          <List title="Red flags" items={a.redFlags} tone="warn" />
          {a.hiddenRequirements.length > 0 && (
            <div className="bg-amber-50 border border-amber-200 rounded-lg p-2">
              <p className="text-xs font-medium text-amber-800 flex items-center gap-1">
                <AlertTriangle className="w-3.5 h-3.5" /> Hidden requirements — the client checks these in the proposal
              </p>
              <ul dir="auto" className="mt-1 space-y-0.5 text-sm text-amber-900 list-disc ps-5">
                {a.hiddenRequirements.map((x, i) => <li key={i}>{x}</li>)}
              </ul>
            </div>
          )}
          {a.advice && <p className="text-sm text-gray-800"><span className="text-xs font-medium text-gray-600">Advice: </span><span dir="auto">{a.advice}</span></p>}
          <p className="text-xs text-gray-400">A model&apos;s opinion, not a fact: check the listing yourself before applying.</p>
        </div>
      ) : !canEdit && (
        <p className="text-sm text-gray-500">This listing has not been checked yet.</p>
      )}
    </div>
  );
}

/**
 * The task explained for the developer: what is asked, the stack, the level and the hours, samples of a similar
 * result (each with a web search to see real ones) and what to ask the client, so the order can be judged at once.
 */
function DeveloperBrief({ a }: { a: JobAnalysis }) {
  const hours = a.hoursMin && a.hoursMax ? (a.hoursMin === a.hoursMax ? `${a.hoursMin} h` : `${a.hoursMin}–${a.hoursMax} h`) : null;
  const hasBrief = a.brief || (a.stack && a.stack.length > 0) || a.level || hours;
  if (!hasBrief) return <List title="What the work really includes" items={a.scope} />;
  return (
    <div className="bg-white border border-gray-200 rounded-lg p-3 space-y-3">
      <p className="text-xs font-semibold text-gray-700 flex items-center gap-1">
        <Wrench className="w-3.5 h-3.5 text-violet-500" /> For the developer: what is asked
      </p>
      {a.brief && <p dir="auto" className="text-sm text-gray-900">{a.brief}</p>}
      <div className="flex flex-wrap items-center gap-2 text-sm">
        {a.level && (
          <span className={`px-2 py-0.5 rounded-full text-xs font-semibold ${LEVEL[a.level].style}`} title={a.levelReason ?? undefined}>
            {LEVEL[a.level].label} level
          </span>
        )}
        {hours && <span className="text-gray-700">≈ {hours} of work</span>}
        {a.effectiveRate && <span className="text-xs text-gray-500">({a.effectiveRate})</span>}
      </div>
      {a.levelReason && <p dir="auto" className="text-xs text-gray-600">{a.levelReason}</p>}
      {a.stack && a.stack.length > 0 && (
        <div>
          <p className="text-xs font-medium text-gray-600">Stack</p>
          <div className="mt-1 flex flex-wrap gap-1.5">
            {a.stack.map((x, i) => <span key={i} dir="auto" className="px-2 py-0.5 rounded bg-gray-100 text-xs text-gray-800">{x}</span>)}
          </div>
        </div>
      )}
      <List title="What to build and hand over" items={a.scope} />
      {a.examples && a.examples.length > 0 && (
        <div>
          <p className="text-xs font-medium text-gray-600">Samples of a similar result</p>
          <ul className="mt-1 space-y-1 text-sm text-gray-800">
            {a.examples.map((x, i) => (
              <li key={i} className="flex flex-wrap items-center gap-x-2">
                <span dir="auto">{x.title}</span>
                <a href={`https://www.google.com/search?q=${encodeURIComponent(x.search)}`} target="_blank" rel="noopener noreferrer"
                  className="inline-flex items-center gap-0.5 text-xs text-indigo-600 hover:underline">
                  see examples <ExternalLink className="w-3 h-3" />
                </a>
              </li>
            ))}
          </ul>
        </div>
      )}
      <List title="Ask the client before bidding" items={a.questions} />
    </div>
  );
}
