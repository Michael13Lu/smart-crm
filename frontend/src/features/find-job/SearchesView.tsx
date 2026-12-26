"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Loader2 } from "lucide-react";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type JobSearchRun, type VacancySources } from "@/services/vacancies.service";
import { moment } from "./shared";

/** What one search gave, and which source failed. */
export function SearchReport({ run, onOpen }: { run: JobSearchRun; onOpen?: () => void }) {
  const r = run.report;
  return (
    <article className="space-y-1.5 rounded-xl border border-gray-100 bg-white p-4 text-sm">
      <h3 className="break-words font-semibold text-gray-900"><span dir="auto">{run.profileName}</span>: {r.added === 0 ? "nothing new" : `${r.added} new`}
        {onOpen && r.added > 0 && <button onClick={onOpen} className="ms-2 text-xs font-medium text-indigo-700 underline">Show</button>}</h3>
      <p className="text-xs text-gray-600">
        {[`${r.checked} vacancies compared`, `${r.notFitting} do not fit`, r.alreadySaved > 0 && `${r.alreadySaved} already here`, r.old > 0 && `${r.old} published too long ago`, r.leftOut > 0 && `${r.leftOut} more passed and wait for the next search`, r.read > 0 && `AI read ${r.read}${r.readNotFitting > 0 ? `, ${r.readNotFitting} of them turned out not to fit` : ""}`, r.notified && "sent to Telegram"].filter(Boolean).join(" · ")}
      </p>
      <ul className="flex flex-wrap gap-x-4 gap-y-1 text-xs">
        {r.sources.map((s) => <li key={s.source} className={s.error ? "text-red-700" : "text-gray-600"}>{s.source}: {s.error ?? [s.found, s.note].filter((x) => x != null).join(", ")}</li>)}
      </ul>
      <p className="text-xs text-gray-500">{moment(run.startedAt)} · {run.manual ? "by hand" : "by the schedule"}</p>
    </article>
  );
}

export function SearchesView({ sources }: { sources: VacancySources }) {
  const [runs, setRuns] = useState<JobSearchRun[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { vacanciesService.searches().then(setRuns).catch((e) => setError(apiError(e, "Could not load the searches."))); }, []);
  return (
    <div className="space-y-3">
      <section className="space-y-3 rounded-xl border border-gray-100 bg-white p-4 text-sm text-gray-700">
        <h3 className="font-semibold text-gray-900">Where Smart CRM looks</h3>
        <ul className="space-y-1">
          {sources.sources.filter((s) => s.url).map((s) => <li key={s.name}><a href={s.url!} target="_blank" rel="noopener noreferrer" className="font-medium text-indigo-700 hover:underline">{s.name}</a>: {s.about}</li>)}
        </ul>
        <div className={`space-y-1 rounded-lg p-3 ${sources.mailConnected ? "bg-emerald-50 text-emerald-900" : "bg-amber-50 text-amber-900"}`}>
          <p className="font-medium">{sources.mailBoards.join(", ")}: through job alert emails</p>
          <p>These sites do not give their vacancies to programs, but they email them to you. Turn on job alerts there, to the mailbox connected in Settings: Smart CRM reads only the emails of these sites and changes nothing.</p>
          <p>{sources.mailConnected ? "Your mailbox is connected." : <>No mailbox is connected yet. <Link href="/settings" className="font-medium underline">Open Settings</Link></>}</p>
        </div>
        <div className={`space-y-1 rounded-lg p-3 ${sources.webReady ? "bg-emerald-50 text-emerald-900" : "bg-amber-50 text-amber-900"}`}>
          <p className="font-medium">{sources.webSites.join(", ")}: through a web search</p>
          <p>Smart CRM asks a search engine and saves the link and the few lines it shows; it does not open these sites. A search engine can be late: check that a vacancy is still open.</p>
          <p>{sources.webReady ? "The web search is on." : "The web search is off: its free key is not set on the server yet."}</p>
        </div>
        <p className="text-xs text-gray-600">Other sites, employers’ pages and public channels: ask ChatGPT, Muse or Claude to search there. They read your profiles and add what they find.</p>
      </section>
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      {!runs && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}
      {runs?.length === 0 && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">No searches yet. Press “Search now” in “What I look for”.</p>}
      {runs?.map((r) => <SearchReport key={r.id} run={r} />)}
    </div>
  );
}
