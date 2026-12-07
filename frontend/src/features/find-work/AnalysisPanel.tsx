"use client";

import { useState } from "react";
import { AlertTriangle, Loader2, Sparkles } from "lucide-react";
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

function List({ title, items, tone }: { title: string; items: string[]; tone?: "warn" }) {
  if (items.length === 0) return null;
  return (
    <div>
      <p className={`text-xs font-medium ${tone === "warn" ? "text-red-700" : "text-gray-600"}`}>{title}</p>
      <ul className="mt-1 space-y-0.5 text-sm text-gray-800 list-disc pl-5">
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
          <p className="text-sm text-gray-900">{a.summary}</p>
          {a.fairPrice && (
            <p className="text-sm text-gray-700">
              <span className="text-xs font-medium text-gray-600">Fair price: </span>{a.fairPrice}
              {a.budgetFit && (
                <span className={`ml-2 px-1.5 py-0.5 rounded text-xs font-medium ${BUDGET_FIT[a.budgetFit].style}`}>
                  {BUDGET_FIT[a.budgetFit].label(a.budgetGap ?? null)}
                </span>
              )}
            </p>
          )}
          <List title="What the work really includes" items={a.scope} />
          <List title="Red flags" items={a.redFlags} tone="warn" />
          {a.hiddenRequirements.length > 0 && (
            <div className="bg-amber-50 border border-amber-200 rounded-lg p-2">
              <p className="text-xs font-medium text-amber-800 flex items-center gap-1">
                <AlertTriangle className="w-3.5 h-3.5" /> Hidden requirements — the client checks these in the proposal
              </p>
              <ul className="mt-1 space-y-0.5 text-sm text-amber-900 list-disc pl-5">
                {a.hiddenRequirements.map((x, i) => <li key={i}>{x}</li>)}
              </ul>
            </div>
          )}
          {a.advice && <p className="text-sm text-gray-800"><span className="text-xs font-medium text-gray-600">Advice: </span>{a.advice}</p>}
          <p className="text-xs text-gray-400">A model&apos;s opinion, not a fact: check the listing yourself before applying.</p>
        </div>
      ) : !canEdit && (
        <p className="text-sm text-gray-500">This listing has not been checked yet.</p>
      )}
    </div>
  );
}
