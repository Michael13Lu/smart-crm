"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Loader2 } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type JobSearchRun, type VacancySources } from "@/services/vacancies.service";
import { moment } from "./shared";

/** What one search gave, and which source failed. */
export function SearchReport({ run, onOpen }: { run: JobSearchRun; onOpen?: () => void }) {
  useLang();
  const r = run.report;
  return (
    <article className="space-y-1.5 rounded-xl border border-gray-100 bg-white p-4 text-sm">
      <h3 className="break-words font-semibold text-gray-900"><span dir="auto">{run.profileName}</span>: {r.added === 0 ? tr("nothing new") : tr("{added} new", { added: r.added })}
        {onOpen && r.added > 0 && <button onClick={onOpen} className="ms-2 text-xs font-medium text-indigo-700 underline">{tr("Show")}</button>}</h3>
      <p className="text-xs text-gray-600">
        {[tr("{checked} vacancies compared", { checked: r.checked }), tr("{notFitting} do not fit", { notFitting: r.notFitting }), r.alreadySaved > 0 && tr("{alreadySaved} already here", { alreadySaved: r.alreadySaved }), r.old > 0 && tr("{old} published too long ago", { old: r.old }), r.leftOut > 0 && tr("{leftOut} more passed and wait for the next search", { leftOut: r.leftOut }), r.read > 0 && tr("AI read {read}{x}", { read: r.read, x: r.readNotFitting > 0 ? `, ${tr("{readNotFitting} of them turned out not to fit", { readNotFitting: r.readNotFitting })}` : "" }), r.notified && tr("sent to Telegram")].filter(Boolean).join(" · ")}
      </p>
      <ul className="flex flex-wrap gap-x-4 gap-y-1 text-xs">
        {r.sources.map((s) => <li key={s.source} className={s.error ? "text-red-700" : "text-gray-600"}>{trServer(s.source)}: {s.error ? trServer(s.error, "; ") : [s.found, s.note && trServer(s.note, ", ")].filter((x) => x != null).join(", ")}</li>)}
      </ul>
      <p className="text-xs text-gray-500">{moment(run.startedAt)} · {run.manual ? tr("by hand") : tr("by the schedule")}</p>
    </article>
  );
}

export function SearchesView({ sources }: { sources: VacancySources }) {
  useLang();
  const [runs, setRuns] = useState<JobSearchRun[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { vacanciesService.searches().then(setRuns).catch((e) => setError(apiError(e, tr("Could not load the searches.")))); }, []);
  return (
    <div className="space-y-3">
      <section className="space-y-3 rounded-xl border border-gray-100 bg-white p-4 text-sm text-gray-700">
        <h3 className="font-semibold text-gray-900">{tr("Where Smart CRM looks")}</h3>
        <ul className="space-y-1">
          {sources.sources.filter((s) => s.url).map((s) => <li key={s.name}><a href={s.url!} target="_blank" rel="noopener noreferrer" className="font-medium text-indigo-700 hover:underline">{s.name}</a>: {trServer(s.about)}</li>)}
        </ul>
        <div className={`space-y-1 rounded-lg p-3 ${sources.mailConnected ? "bg-emerald-50 text-emerald-900" : "bg-amber-50 text-amber-900"}`}>
          <p className="font-medium">{tr("{mailBoards}: through job alert emails", { mailBoards: sources.mailBoards.join(", ") })}</p>
          <p>{tr("These sites do not give their vacancies to programs, but they email them to you. Turn on job alerts there, to the mailbox connected in Settings: Smart CRM reads only the emails of these sites and changes nothing.")}</p>
          <p>{sources.mailConnected ? tr("Your mailbox is connected.") : <>{tr("No mailbox is connected yet.")} <Link href="/settings" className="font-medium underline">{tr("Open Settings")}</Link></>}</p>
        </div>
        <div className={`space-y-1 rounded-lg p-3 ${sources.webReady ? "bg-emerald-50 text-emerald-900" : "bg-amber-50 text-amber-900"}`}>
          <p className="font-medium">{tr("{webSites}: through a web search", { webSites: sources.webSites.join(", ") })}</p>
          <p>{tr("Smart CRM asks a search engine and saves the link and the few lines it shows; it does not open these sites. A search engine can be late: check that a vacancy is still open.")}</p>
          <p>{sources.webReady ? tr("The web search is on.") : tr("The web search is off: its free key is not set on the server yet.")}</p>
        </div>
        <p className="text-xs text-gray-600">{tr("Other sites, employers’ pages and public channels: ask ChatGPT, Muse or Claude to search there. They read your profiles and add what they find.")}</p>
      </section>
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      {!runs && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}
      {runs?.length === 0 && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">{tr("No searches yet. Press “Search now” in “What I look for”.")}</p>}
      {runs?.map((r) => <SearchReport key={r.id} run={r} />)}
    </div>
  );
}
