"use client";

import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "next/navigation";
import { Loader2, Plus, Sparkles, UserSearch } from "lucide-react";
import { apiError } from "@/services/projects.service";
import { vacanciesService, type FitGroup, type JobCv, type JobProfile, type JobSearchRun, type Vacancy, type VacancySources } from "@/services/vacancies.service";
import { CvsView } from "./CvsView";
import { EMPTY_FACTS, FIT, STAGES, stageOf } from "./shared";
import { ProfilesView } from "./ProfilesView";
import { SearchReport, SearchesView } from "./SearchesView";
import { VacancyCard } from "./VacancyCard";
import { VacancyForm } from "./VacancyForm";

const chip = (on: boolean) => `rounded-lg px-3 py-1.5 text-xs ${on ? "bg-gray-900 text-white" : "bg-white text-gray-700 hover:bg-gray-100"}`;
const GROUPS = Object.keys(FIT) as FitGroup[];

/** The search for a paid position. Orders and freelance projects are on another page, Find work. */
export function FindJobView() {
  /** A reminder on the Today page leads to its vacancy: /find-job?open=… */
  const linked = useSearchParams().get("open");
  const [tab, setTab] = useState<"vacancies" | "profiles" | "cvs" | "searches">("vacancies");
  const [cvs, setCvs] = useState<JobCv[]>([]);
  const [items, setItems] = useState<Vacancy[] | null>(null);
  const [profiles, setProfiles] = useState<JobProfile[]>([]);
  const [sources, setSources] = useState<VacancySources | null>(null);
  /** The profile that is being searched with. */
  const [searching, setSearching] = useState<string | null>(null);
  const [lastRun, setLastRun] = useState<JobSearchRun | null>(null);
  const [profileId, setProfileId] = useState("");
  const [chosenStage, setStage] = useState("");
  /** "" = what fits and what is to clarify; those that do not fit are one click away. */
  const [group, setGroup] = useState<FitGroup | "">("");
  const [query, setQuery] = useState("");
  const [open, setOpen] = useState<string | null>(linked);
  const [adding, setAdding] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      const [list, mine] = await Promise.all([vacanciesService.list(profileId), vacanciesService.profiles()]);
      setItems(list);
      setProfiles(mine);
    } catch (e) { setError(apiError(e, "Could not load the vacancies.")); }
  }, [profileId]);
  useEffect(() => {
    let current = true;
    Promise.all([vacanciesService.list(profileId), vacanciesService.profiles()])
      .then(([list, mine]) => { if (current) { setItems(list); setProfiles(mine); } })
      .catch((e) => { if (current) setError(apiError(e, "Could not load the vacancies.")); });
    return () => { current = false; };
  }, [profileId]);

  const loadCvs = useCallback(() => vacanciesService.cvs().then(setCvs).catch((e) => setError(apiError(e, "Could not load your CVs."))), []);
  useEffect(() => { void loadCvs(); }, [loadCvs]);
  const loaded = items !== null;
  useEffect(() => { if (loaded && linked) document.getElementById(linked)?.scrollIntoView({ block: "start" }); }, [loaded, linked]);
  useEffect(() => { vacanciesService.sources().then(setSources).catch((e) => setError(apiError(e, "Could not load the sources."))); }, []);

  const waiting = items?.filter((v) => v.readWanted).length ?? 0;
  useEffect(() => {
    if (waiting === 0) return;
    const timer = setInterval(() => void load(), 30_000);
    return () => clearInterval(timer);
  }, [waiting, load]);
  const unread = (items ?? []).filter((v) => !v.readWanted && !v.reading.at && !v.facts.closed && stageOf(v) !== "archive" && (v.facts.description?.length ?? 0) >= 60).length;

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

  const words = query.trim().toLowerCase();
  const fromLink = items?.find((v) => v.id === linked);
  const stage = chosenStage || (fromLink ? stageOf(fromLink) : STAGES[0].key);
  const inStage = (items ?? []).filter((v) => stageOf(v) === stage && (!words || `${v.facts.title} ${v.facts.company ?? ""} ${v.facts.source ?? ""}`.toLowerCase().includes(words)));
  // An application on its way is always shown, whatever the profile says
  const byFit = stage === "found";
  const shown = byFit ? inStage.filter((v) => v.id === linked || (group ? v.fit?.group === group : v.fit?.group !== "No")) : inStage;
  const count = (key: string) => (items ?? []).filter((v) => stageOf(v) === key).length;

  /** Once applied, the vacancy moves to Applications: the page goes there with it. */
  function changed(v?: Vacancy) {
    if (v && stageOf(v) === "applied") setStage("applied");
    void load();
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
      {!items && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}

      {items && sources && tab === "profiles" && <>
        {lastRun && <SearchReport run={lastRun} onOpen={() => show("vacancies")} />}
        <ProfilesView profiles={profiles} sources={sources} busy={busy} searching={searching} onSearch={search} run={run} />
      </>}
      {tab === "cvs" && <CvsView cvs={cvs} onChanged={loadCvs} />}
      {sources && tab === "searches" && <SearchesView sources={sources} />}
      {items && tab === "vacancies" && <>
        {profiles.length === 0 && (
          <p className="rounded-xl bg-amber-50 p-3 text-sm text-amber-900">Say what you look for first: then each vacancy shows whether it fits. <button onClick={() => show("profiles")} className="font-medium underline">Make a profile</button></p>
        )}
        <div className="flex flex-wrap items-center gap-1">
          {STAGES.map((s) => <button key={s.key} aria-pressed={stage === s.key} onClick={() => setStage(s.key)} className={chip(stage === s.key)}>{s.label} ({count(s.key)})</button>)}
          <button onClick={() => { setAdding(true); setError(""); }} className="ms-auto inline-flex items-center gap-1 rounded-lg bg-indigo-600 px-3 py-1.5 text-xs text-white hover:bg-indigo-700"><Plus className="h-3.5 w-3.5" /> Add a vacancy</button>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <input type="search" aria-label="Search vacancies" placeholder="Title, company, source" value={query} onChange={(e) => setQuery(e.target.value)} className="min-w-40 flex-1 rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm text-gray-900" />
          {profiles.length > 0 && (
            <select aria-label="Compare with" value={profileId} onChange={(e) => setProfileId(e.target.value)} className="max-w-full rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm text-gray-900">
              <option value="">Best of my profiles</option>
              {profiles.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
            </select>
          )}
          {byFit && profiles.length > 0 && <span className="flex flex-wrap gap-1">
            {GROUPS.map((g) => <button key={g} aria-pressed={group === g} onClick={() => setGroup(group === g ? "" : g)} className={chip(group === g)}>{FIT[g].label} ({inStage.filter((v) => v.fit?.group === g).length})</button>)}
          </span>}
        </div>
        {sources?.readerReady && (waiting > 0 || unread > 0) && (
          <p className="flex flex-wrap items-center gap-x-3 gap-y-1 rounded-xl bg-violet-50 p-3 text-xs text-violet-900">
            {waiting > 0 && <span>AI is reading: {waiting} left, about two a minute. You can close the page.</span>}
            {unread > 0 && <><span>Not read by AI: {unread}. It translates them and finds the hours, pay and languages in the text.</span>
              <button disabled={busy} onClick={() => run(() => vacanciesService.readAll())} className="inline-flex items-center gap-1 rounded-lg bg-violet-700 px-3 py-1.5 text-white hover:bg-violet-800 disabled:opacity-60"><Sparkles className="h-3.5 w-3.5" /> Read them</button></>}
          </p>
        )}
        {adding && <VacancyForm initial={EMPTY_FACTS} busy={busy} onCancel={() => { setAdding(false); setError(""); }} onSave={async (f) => { if (await run(() => vacanciesService.create(f))) setAdding(false); }} />}
        {shown.length === 0 && !adding && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">
          {items.length === 0 ? "No vacancies yet. Press “Search now” in “What I look for”, add one yourself, or ask an assistant." : byFit && inStage.length > 0 && !group ? "Nothing here fits. See “Does not fit” to check why." : "Nothing here."}</p>}
        <div className="space-y-2">{shown.map((v) => <VacancyCard key={v.id} v={v} cvs={cvs} open={open === v.id} onToggle={() => setOpen(open === v.id ? null : v.id)} onChanged={changed} />)}</div>
      </>}
    </div>
  );
}
