"use client";

import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "next/navigation";
import { Loader2, Plus, Sparkles, UserSearch } from "lucide-react";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type FindVacancies, type JobCv, type JobProfile, type JobSearchRun, type Vacancy, type VacancyFilter, type VacancyPage, type VacancySources, type VacancyStage } from "@/services/vacancies.service";
import { CvsView } from "./CvsView";
import { FilterPanel, EMPTY_FILTER, savedFilter, saveFilter } from "./FilterPanel";
import { EMPTY_FACTS, STAGES, stageOf } from "./shared";
import { ProfilesView } from "./ProfilesView";
import { SearchReport, SearchesView } from "./SearchesView";
import { VacancyCard } from "./VacancyCard";
import { VacancyForm } from "./VacancyForm";

const chip = (on: boolean) => `rounded-lg px-3 py-1.5 text-xs ${on ? "bg-gray-900 text-white" : "bg-white text-gray-700 hover:bg-gray-100"}`;
const STEP = 50;
const selectClass = "max-w-full rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm text-gray-900";

/** The search for a paid position. Orders and freelance projects are on another page, Find work. */
export function FindJobView() {
  /** A reminder on the Today page leads to its vacancy: /find-job?open=… */
  const linked = useSearchParams().get("open");
  const [tab, setTab] = useState<"vacancies" | "profiles" | "cvs" | "searches">("vacancies");
  const [cvs, setCvs] = useState<JobCv[]>([]);
  const [page, setPage] = useState<VacancyPage | null>(null);
  const [profiles, setProfiles] = useState<JobProfile[]>([]);
  const [sources, setSources] = useState<VacancySources | null>(null);
  /** The profile that is being searched with. */
  const [searching, setSearching] = useState<string | null>(null);
  const [lastRun, setLastRun] = useState<JobSearchRun | null>(null);
  /** What is on the screen, and what the list was asked for: typing waits a moment before it asks. */
  const [filter, setFilter] = useState<VacancyFilter>(() => (linked || typeof window === "undefined" ? EMPTY_FILTER : savedFilter()));
  const [asked, setAsked] = useState<FindVacancies>({ filter, take: STEP, open: linked ?? undefined });
  const [open, setOpen] = useState<string | null>(linked);
  const [adding, setAdding] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      const [found, mine] = await Promise.all([vacanciesService.find(asked), vacanciesService.profiles()]);
      setPage(found);
      setProfiles(mine);
    } catch (e) { setError(apiError(e, "Could not load the vacancies.")); }
  }, [asked]);
  useEffect(() => {
    let current = true;
    Promise.all([vacanciesService.find(asked), vacanciesService.profiles()])
      .then(([found, mine]) => { if (current) { setPage(found); setProfiles(mine); } })
      .catch((e) => { if (current) setError(apiError(e, "Could not load the vacancies.")); });
    return () => { current = false; };
  }, [asked]);
  useEffect(() => {
    if (filter === asked.filter) return;
    const timer = setTimeout(() => { saveFilter(filter); setAsked((a) => ({ ...a, filter, take: STEP })); }, 300);
    return () => clearTimeout(timer);
  }, [filter, asked.filter]);

  const loadCvs = useCallback(() => vacanciesService.cvs().then(setCvs).catch((e) => setError(apiError(e, "Could not load your CVs."))), []);
  useEffect(() => { void loadCvs(); }, [loadCvs]);
  const loaded = page !== null;
  useEffect(() => { if (loaded && linked) document.getElementById(linked)?.scrollIntoView({ block: "start" }); }, [loaded, linked]);
  useEffect(() => { vacanciesService.sources().then(setSources).catch((e) => setError(apiError(e, "Could not load the sources."))); }, []);

  const waiting = page?.waiting ?? 0;
  useEffect(() => {
    if (waiting === 0) return;
    const timer = setInterval(() => void load(), 30_000);
    return () => clearInterval(timer);
  }, [waiting, load]);
  const unread = (page?.vacancies ?? []).filter((v) => !v.readWanted && !v.reading.at && !v.facts.closed && stageOf(v) !== "Archive" && (v.facts.description?.length ?? 0) >= 60).map((v) => v.id);

  async function search(id: string) {
    setSearching(id);
    setError("");
    setLastRun(null);
    try { setLastRun(await vacanciesService.search(id)); await load(); }
    catch (e) { setError(apiError(e, "The search did not finish.")); }
    finally { setSearching(null); }
  }
  async function run(action: () => Promise<unknown>) {
    setBusy(true);
    setError("");
    try { await action(); await load(); return true; }
    catch (e) { setError(apiError(e, "Could not save.")); return false; }
    finally { setBusy(false); }
  }

  function show(next: typeof tab) { setTab(next); setError(""); }

  const stage = page?.stage ?? "Found";
  const setStage = (next: VacancyStage) => setAsked((a) => ({ ...a, stage: next, take: STEP }));
  const profile = profiles.find((p) => p.id === asked.profileId) ?? profiles.find((p) => p.enabled);

  /** Once applied, the vacancy moves to Applications: the page goes there with it. */
  function changed(v?: Vacancy) {
    if (v && stageOf(v) === "Applied" && stage !== "Applied") setStage("Applied");
    else void load();
    void loadCvs();
  }

  return (
    <div className="space-y-4">
      <div className="space-y-2 rounded-xl border border-gray-100 bg-white p-4">
        <h2 className="inline-flex items-center gap-2 text-base font-semibold text-gray-900"><UserSearch className="h-5 w-5 text-indigo-500" /> Find job</h2>
        <p className="text-sm text-gray-600">Vacancies: a position with regular pay. Orders and freelance projects are in Find work. Smart CRM and your assistants search for them; you apply yourself.</p>
        <div className="flex flex-wrap gap-1 rounded-lg bg-gray-50 p-1">
          <button aria-pressed={tab === "vacancies"} onClick={() => show("vacancies")} className={chip(tab === "vacancies")}>Vacancies</button>
          <button aria-pressed={tab === "profiles"} onClick={() => show("profiles")} className={chip(tab === "profiles")}>What I look for{profiles.length ? ` (${profiles.length})` : ""}</button>
          <button aria-pressed={tab === "cvs"} onClick={() => show("cvs")} className={chip(tab === "cvs")}>My CVs{cvs.length ? ` (${cvs.length})` : ""}</button>
          <button aria-pressed={tab === "searches"} onClick={() => show("searches")} className={chip(tab === "searches")}>Searches and sources</button>
        </div>
      </div>
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      {!page && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}

      {page && sources && tab === "profiles" && <>
        {lastRun && <SearchReport run={lastRun} onOpen={() => show("vacancies")} />}
        <ProfilesView profiles={profiles} sources={sources} busy={busy} searching={searching} onSearch={search} run={run} />
      </>}
      {tab === "cvs" && <CvsView cvs={cvs} onChanged={loadCvs} />}
      {sources && tab === "searches" && <SearchesView sources={sources} />}
      {page && tab === "vacancies" && <>
        {profiles.length === 0 && (
          <p className="rounded-xl bg-amber-50 p-3 text-sm text-amber-900">Say what you look for first: then each vacancy shows whether it fits. <button onClick={() => show("profiles")} className="font-medium underline">Make a profile</button></p>
        )}
        <div className="flex flex-wrap items-center gap-1">
          {STAGES.map((s) => <button key={s.key} aria-pressed={stage === s.key} onClick={() => setStage(s.key)} className={chip(stage === s.key)}>{s.label} ({page.stages[s.key] ?? 0})</button>)}
          <button onClick={() => { setAdding(true); setError(""); }} className="ms-auto inline-flex items-center gap-1 rounded-lg bg-indigo-600 px-3 py-1.5 text-xs text-white hover:bg-indigo-700"><Plus className="h-3.5 w-3.5" /> Add a vacancy</button>
        </div>
        {stage === "Found" && profiles.some((p) => p.enabled) && (
          <div className="space-y-1">
            <div className="flex flex-wrap items-center gap-1">
              <button aria-pressed={filter.recommended} onClick={() => setFilter({ ...filter, recommended: true })} className={chip(filter.recommended)}>Recommended ({page.recommended})</button>
              <button aria-pressed={!filter.recommended} onClick={() => setFilter({ ...filter, recommended: false })} className={chip(!filter.recommended)}>All</button>
            </div>
            <p className="text-xs text-gray-600">{filter.recommended ? "Nothing speaks clearly against you, and something speaks for you. The rest is under “All”; what counts is set in “What I look for”." : "Everything that was found, also what does not fit you."}</p>
          </div>
        )}
        <div className="flex flex-wrap items-center gap-2">
          <input type="search" aria-label="Search vacancies" placeholder="Words: job, company, skill" value={filter.words} onChange={(e) => setFilter({ ...filter, words: e.target.value })} className="min-w-40 flex-1 rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm text-gray-900" />
          <select aria-label="Order" value={filter.sort} onChange={(e) => setFilter({ ...filter, sort: e.target.value as VacancyFilter["sort"] })} className={selectClass}>
            <option value="Newest">Newest first</option>
            {profiles.length > 0 && <option value="BestFit">Best fit first</option>}
            <option value="Pay">Highest pay first</option>
          </select>
          {profiles.length > 0 && (
            <select aria-label="Compare with" value={asked.profileId ?? ""} onChange={(e) => setAsked({ ...asked, profileId: e.target.value || undefined, take: STEP })} className={selectClass}>
              <option value="">Best of my profiles</option>
              {profiles.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
            </select>
          )}
        </div>
        <FilterPanel filter={filter} page={page} country={profile?.criteria.country} busy={busy} onChange={setFilter} onKeepDays={(days) => run(() => vacanciesService.setKeepDays(days))} />
        {sources?.readerReady && (waiting > 0 || unread.length > 0) && (
          <p className="flex flex-wrap items-center gap-x-3 gap-y-1 rounded-xl bg-violet-50 p-3 text-xs text-violet-900">
            {waiting > 0 && <span>AI is reading: {waiting} left, about two a minute. You can close the page.</span>}
            {unread.length > 0 && <><span>Not read by AI on this page: {unread.length}. It translates them and finds the hours, pay and languages in the text.</span>
              <button disabled={busy} onClick={() => run(() => vacanciesService.readAll(unread))} className="inline-flex items-center gap-1 rounded-lg bg-violet-700 px-3 py-1.5 text-white hover:bg-violet-800 disabled:opacity-60"><Sparkles className="h-3.5 w-3.5" /> Read them</button></>}
          </p>
        )}
        {adding && <VacancyForm initial={EMPTY_FACTS} busy={busy} onCancel={() => { setAdding(false); setError(""); }} onSave={async (f) => { if (await run(() => vacanciesService.create(f))) setAdding(false); }} />}
        <p role="status" className="text-xs text-gray-600">{page.total === 1 ? "1 vacancy" : `${page.total} vacancies`}</p>
        {page.total === 0 && !adding && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">
          {Object.keys(page.stages).length === 0 ? "No vacancies yet. Press “Search now” in “What I look for”, add one yourself, or ask an assistant." : page.stages[stage] ? (stage === "Found" && filter.recommended && page.recommended === 0 ? "Nothing to recommend with these filters. Look under “All”." : "Nothing passes the filters.") : "Nothing here."}</p>}
        <div className="space-y-2">{page.vacancies.map((v) => <VacancyCard key={v.id} v={v} cvs={cvs} open={open === v.id} onToggle={() => setOpen(open === v.id ? null : v.id)} onChanged={changed} />)}</div>
        {page.total > page.vacancies.length && <button onClick={() => setAsked({ ...asked, take: asked.take + STEP })} className="w-full rounded-xl border border-gray-200 bg-white px-4 py-3 text-sm text-gray-700 hover:bg-gray-50">Show more ({page.total - page.vacancies.length})</button>}
      </>}
    </div>
  );
}
