"use client";

import { useCallback, useEffect, useState } from "react";
import { Loader2, Plus, Search } from "lucide-react";
import {
  prospectsService, type Prospect, type ProspectNiche, type ProspectStats, type ProspectStatus,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { useAuth } from "@/lib/auth-context";
import { ProspectCard } from "./ProspectCard";
import { ProspectForm } from "./ProspectForm";
import { NICHE_LABEL, STATUS_LABEL, STATUSES } from "./constants";

type Filter = { kind: "all" } | { kind: "due" } | { kind: "status"; status: ProspectStatus };

/** Outreach to local businesses: add by hand, check the site, write a personal message, follow up. */
export function ProspectsView() {
  const { isManager } = useAuth();
  const [filter, setFilter] = useState<Filter>({ kind: "all" });
  const [niche, setNiche] = useState<ProspectNiche | "">("");
  const [q, setQ] = useState("");
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<Prospect[] | null>(null);
  const [stats, setStats] = useState<ProspectStats | null>(null);
  const [now, setNow] = useState(0);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    Promise.all([
      prospectsService.list({
        status: filter.kind === "status" ? filter.status : undefined,
        due: filter.kind === "due" || undefined,
        niche: niche || undefined,
        q: query || undefined,
      }),
      prospectsService.stats(),
    ]).then(([list, s]) => {
      if (cancelled) return;
      setItems(list);
      setStats(s);
      setNow(Date.now());
    }).catch((e) => { if (!cancelled) setError(apiError(e, "Failed to load businesses.")); });
    return () => { cancelled = true; };
  }, [filter, niche, query, reload]);

  const refresh = useCallback(() => setReload((n) => n + 1), []);

  function changed(p: Prospect) {
    setItems((list) => (list ?? []).map((x) => (x.id === p.id ? p : x)));
    prospectsService.stats().then(setStats).catch(() => {});
  }

  function removed(id: string) {
    setItems((list) => (list ?? []).filter((x) => x.id !== id));
    prospectsService.stats().then(setStats).catch(() => {});
  }

  const chip = (active: boolean) =>
    `px-3 py-1.5 text-sm rounded-lg whitespace-nowrap ${active ? "bg-indigo-600 text-white" : "text-gray-600 hover:bg-gray-100"}`;

  return (
    <div className="space-y-4 max-w-5xl">
      <div className="flex flex-wrap items-center gap-2">
        <form onSubmit={(e) => { e.preventDefault(); setItems(null); setQuery(q.trim()); }} className="relative flex-1 min-w-[200px]">
          <Search className="w-4 h-4 text-gray-400 absolute left-3 top-1/2 -translate-y-1/2" />
          <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Name, city or phone"
            className="w-full pl-9 pr-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500" />
        </form>
        <select value={niche} onChange={(e) => { setItems(null); setNiche(e.target.value as ProspectNiche | ""); }}
          className="px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white">
          <option value="">All niches</option>
          {(Object.keys(NICHE_LABEL) as ProspectNiche[]).map((n) => (
            <option key={n} value={n}>{NICHE_LABEL[n]}{stats ? ` (${stats.byNiche[n] ?? 0})` : ""}</option>
          ))}
        </select>
        {isManager && (
          <button onClick={() => setAdding(true)}
            className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700">
            <Plus className="w-4 h-4" /> Add business
          </button>
        )}
      </div>

      {adding && (
        <ProspectForm onCancel={() => setAdding(false)}
          onSaved={() => { setAdding(false); setFilter({ kind: "all" }); refresh(); }} />
      )}

      {/* Funnel: click a stage to see its businesses */}
      <div className="flex gap-1 overflow-x-auto pb-1">
        <button onClick={() => { setItems(null); setFilter({ kind: "all" }); }} className={chip(filter.kind === "all")}>
          All {stats ? `(${stats.total})` : ""}
        </button>
        <button onClick={() => { setItems(null); setFilter({ kind: "due" }); }}
          className={`${chip(filter.kind === "due")} ${filter.kind !== "due" && stats?.followUpsDue ? "text-red-600 font-medium" : ""}`}>
          Follow up now {stats ? `(${stats.followUpsDue})` : ""}
        </button>
        {STATUSES.map((s) => (
          <button key={s} onClick={() => { setItems(null); setFilter({ kind: "status", status: s }); }}
            className={chip(filter.kind === "status" && filter.status === s)}>
            {STATUS_LABEL[s]} {stats ? `(${stats.byStatus[s] ?? 0})` : ""}
          </button>
        ))}
      </div>

      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}

      {items === null ? (
        <div className="flex justify-center py-12"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>
      ) : items.length === 0 ? (
        <div className="text-center py-12 px-4 text-sm text-gray-500 bg-white rounded-xl border border-gray-100 space-y-1">
          <p>No businesses here yet.</p>
          {isManager && filter.kind === "all" && (
            <p>Find a business on Google Maps or B144, then press “Add business” — the site is checked and a message drafted for you.</p>
          )}
        </div>
      ) : (
        <div className="space-y-3">
          {items.map((p) => (
            <ProspectCard key={p.id} prospect={p} now={now} canEdit={isManager} onChanged={changed} onRemoved={removed} />
          ))}
        </div>
      )}
    </div>
  );
}
