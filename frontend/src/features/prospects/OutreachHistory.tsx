"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Handshake } from "lucide-react";
import { prospectsService, type Meeting, type Prospect, type ProspectContact } from "@/services/prospects.service";
import { israelDateTime } from "@/lib/israelTime";
import { KIND_LABEL, MEETING_STATE_LABEL, OUTCOME_LABEL } from "./constants";

/**
 * On a client (and its orders): the outreach that led to it — the business card, the meetings and their summaries,
 * the latest log entries. Read-only here; the full history is on the business page.
 */
export function OutreachHistory({ leadId }: { leadId: string }) {
  const [data, setData] = useState<{ p: Prospect; log: ProspectContact[]; meetings: Meeting[] } | null>(null);

  useEffect(() => {
    let cancelled = false;
    prospectsService.byLead(leadId).then(async (p) => {
      if (!p || cancelled) return;
      const [log, meetings] = await Promise.all([prospectsService.contacts(p.id), prospectsService.meetings(p.id)]);
      if (!cancelled) setData({ p, log, meetings });
    }).catch(() => {});
    return () => { cancelled = true; };
  }, [leadId]);

  if (!data) return null;
  const { p, log, meetings } = data;
  return (
    <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-5 space-y-3">
      <div className="flex flex-wrap items-center gap-2">
        <Handshake className="w-4 h-4 text-indigo-600" />
        <h3 className="text-sm font-semibold text-gray-900">From outreach</h3>
        <Link href={`/prospects/${p.id}`} className="text-sm text-indigo-600 hover:underline">{p.name}</Link>
        {p.score != null && <span className="text-xs text-gray-500">score {p.score}</span>}
        <span className="text-xs text-gray-500">· contacted {p.contactCount}×</span>
      </div>

      {meetings.length > 0 && (
        <div className="space-y-2">
          {meetings.map((m) => (
            <div key={m.id} className="text-sm border-l-2 border-violet-200 pl-3">
              <div className="text-xs text-gray-500">
                {israelDateTime(m.startsAt)} · {MEETING_STATE_LABEL[m.state]}
                {m.nextStep && ` · next: ${m.nextStep}${m.nextStepAt ? ` (${israelDateTime(m.nextStepAt)})` : ""}`}
              </div>
              {m.summary && <p className="text-gray-700 whitespace-pre-line">{m.summary}</p>}
              {m.agreements && <p className="text-gray-700 whitespace-pre-line"><b className="font-medium">Agreed:</b> {m.agreements}</p>}
            </div>
          ))}
        </div>
      )}

      {log.length > 0 && (
        <ul className="space-y-1 text-xs text-gray-600">
          {log.slice(0, 5).map((c) => (
            <li key={c.id}>
              {israelDateTime(c.occurredAt)} · {KIND_LABEL[c.kind]}{c.outcome !== "None" ? ` · ${OUTCOME_LABEL[c.outcome]}` : ""}
              {c.text ? ` — ${c.text.length > 120 ? c.text.slice(0, 120) + "…" : c.text}` : ""}
            </li>
          ))}
          {log.length > 5 && <li><Link href={`/prospects/${p.id}`} className="text-indigo-600 hover:underline">All {log.length} entries →</Link></li>}
        </ul>
      )}
    </div>
  );
}
