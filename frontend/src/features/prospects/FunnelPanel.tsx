"use client";

import { useEffect, useState } from "react";
import { Loader2, X } from "lucide-react";
import { ltr, msg, tr, useLang } from "@/lib/i18n";
import { prospectsService, type Funnel, type FunnelRow } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";

const STAGES: [keyof FunnelRow, string][] = [
  ["total", msg("Found")], ["contacted", msg("Contacted")], ["replied", msg("Replied")], ["meetings", msg("Met")], ["proposals", msg("Proposal")], ["won", msg("Won")],
];

function pct(part: number, whole: number) {
  return whole === 0 ? "—" : `${Math.round((part / whole) * 100)}%`;
}

/**
 * How far businesses got, overall and per group, and whether the score tells the truth:
 * of the businesses contacted in each score band, how many replied.
 */
export function FunnelPanel({ onClose }: { onClose: () => void }) {
  useLang();
  const [f, setF] = useState<Funnel | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let cancelled = false;
    prospectsService.funnel().then((x) => { if (!cancelled) setF(x); })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the funnel."))); });
    return () => { cancelled = true; };
  }, []);

  const row = (r: FunnelRow, bold = false) => (
    <tr key={r.key} className={`border-t border-gray-50 ${bold ? "font-semibold text-gray-900" : "text-gray-700"}`}>
      <td className="py-1.5 pe-3">{r.key === "all" ? tr("All businesses") : r.key === "none" ? tr("No group") : r.label}</td>
      {STAGES.map(([k], i) => (
        <td key={k} className="py-1.5 px-2 text-end tabular-nums">
          {r[k] as number}
          {i > 0 && <span className="ms-1 text-[11px] text-gray-400">{pct(r[k] as number, r[STAGES[i - 1][0]] as number)}</span>}
        </td>
      ))}
      <td className="py-1.5 ps-2 text-end tabular-nums text-red-600">{r.doNotContact || ""}</td>
    </tr>
  );

  return (
    <div className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center gap-2">
        <h2 className="text-sm font-semibold text-gray-900">{tr("Funnel")}</h2>
        <span className="text-xs text-gray-500">{tr("Each stage counts everyone who reached it; the small % is from the stage before.")}</span>
        <button onClick={onClose} className="ms-auto text-gray-400 hover:text-gray-700"><X className="w-4 h-4" /></button>
      </div>
      {error && <p className="text-sm text-red-700">{error}</p>}
      {!f ? (
        <div className="flex justify-center py-4"><Loader2 className="w-5 h-5 animate-spin text-gray-400" /></div>
      ) : (
        <div className="grid gap-4 xl:grid-cols-3">
          <div className="xl:col-span-2 overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="text-xs text-gray-500">
                  <th className="text-start font-medium pb-1">{tr("Group")}</th>
                  {STAGES.map(([k, t]) => <th key={k} className="text-end font-medium pb-1 px-2">{tr(t)}</th>)}
                  <th className="text-end font-medium pb-1 ps-2" title={tr("Asked not to be contacted")}>{tr("Refused")}</th>
                </tr>
              </thead>
              <tbody>
                {row(f.all, true)}
                {f.byGroup.map((r) => row(r))}
              </tbody>
            </table>
          </div>
          <div className="max-w-sm">
            <p className="text-xs font-medium text-gray-600 mb-1">{tr("Does the score predict replies?")}</p>
            <table className="w-full text-sm">
              <thead>
                <tr className="text-xs text-gray-500">
                  <th className="text-start font-medium pb-1">{tr("Score")}</th>
                  <th className="text-end font-medium pb-1">{tr("Contacted")}</th>
                  <th className="text-end font-medium pb-1">{tr("Replied")}</th>
                </tr>
              </thead>
              <tbody>
                {f.byScore.map((b) => (
                  <tr key={b.band} className="border-t border-gray-50 text-gray-700">
                    <td className="py-1.5">{b.band === "Not scored" ? tr("Not scored") : ltr(b.band)}</td>
                    <td className="py-1.5 text-end tabular-nums">{b.contacted}</td>
                    <td className="py-1.5 text-end tabular-nums">{b.replied} <span className="text-[11px] text-gray-400">{pct(b.replied, b.contacted)}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
            <p className="text-[11px] text-gray-500 mt-2">{tr("If high scores do not reply more often than low ones after 20–30 contacts, change the group values or the weights.")}</p>
          </div>
        </div>
      )}
    </div>
  );
}
