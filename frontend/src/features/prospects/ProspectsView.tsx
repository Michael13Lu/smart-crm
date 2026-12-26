"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { BarChart3, CalendarClock, FileUp, Layers, ListChecks, Loader2, MapPinned, MonitorSmartphone, Tags, Plus, Search } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import {
  prospectGroupsService, prospectsService, prospectTraitsService, type Meeting, type Prospect, type ProspectGroup, type ProspectStats,
  type ProspectStatus, type ProspectTrait,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { useAuth } from "@/lib/auth-context";
import { ProspectCard } from "./ProspectCard";
import { ProspectForm } from "./ProspectForm";
import { GroupsManager } from "./GroupsManager";
import { ImportDialog } from "./ImportDialog";
import { FunnelPanel } from "./FunnelPanel";
import { TraitsManager } from "./TraitsManager";
import { STATUS_LABEL, STATUSES } from "./constants";
import { israelDateTime } from "@/lib/israelTime";

type Filter = { kind: "all" } | { kind: "due" } | { kind: "unscored" } | { kind: "meetings" } | { kind: "doNotContact" }
  | { kind: "status"; status: ProspectStatus };

/** Outreach to local businesses: add by hand, check the site, write a personal message, follow up. */
export function ProspectsView() {
  useLang();
  const { isManager } = useAuth();
  const [filter, setFilter] = useState<Filter>({ kind: "all" });
  /** "" = all groups, "none" = businesses without a group, otherwise a group id. */
  const [group, setGroup] = useState("");
  const [groups, setGroups] = useState<ProspectGroup[]>([]);
  const [managing, setManaging] = useState(false);
  const [panel, setPanel] = useState<"funnel" | "traits" | null>(null);
  const [traits, setTraits] = useState<ProspectTrait[]>([]);
  /** Filter by a characteristic: its id and "checked", "not_checked" or a value. */
  const [byTrait, setByTrait] = useState<{ id: string; value: string } | null>(null);
  const [meetings, setMeetings] = useState<Meeting[]>([]);
  const [q, setQ] = useState("");
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<Prospect[] | null>(null);
  const [stats, setStats] = useState<ProspectStats | null>(null);
  const [now, setNow] = useState(0);
  const [adding, setAdding] = useState(false);
  const [importing, setImporting] = useState(false);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    Promise.all([
      prospectsService.list({
        status: filter.kind === "status" ? filter.status : undefined,
        due: filter.kind === "due" || undefined,
        unscored: filter.kind === "unscored" || undefined,
        meetings: filter.kind === "meetings" || undefined,
        doNotContact: filter.kind === "doNotContact" || undefined,
        groupId: group && group !== "none" ? group : undefined,
        noGroup: group === "none" || undefined,
        q: query || undefined,
        traitId: byTrait?.id,
        traitValue: byTrait?.value,
      }),
      prospectsService.stats(),
      prospectGroupsService.list(),
      prospectsService.openMeetings(),
      prospectTraitsService.list(),
    ]).then(([list, s, g, m, t]) => {
      if (cancelled) return;
      setItems(list);
      setStats(s);
      setGroups(g);
      setMeetings(m);
      setTraits(t);
      setNow(Date.now());
    }).catch((e) => { if (!cancelled) setError(apiError(e, tr("Failed to load businesses."))); });
    return () => { cancelled = true; };
  }, [filter, group, query, byTrait, reload]);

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
          <Search className="w-4 h-4 text-gray-400 absolute start-3 top-1/2 -translate-y-1/2" />
          <input value={q} onChange={(e) => setQ(e.target.value)} placeholder={tr("Name, city or phone")}
            className="w-full ps-9 pe-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500" />
        </form>
        <select value={group} onChange={(e) => { setItems(null); setGroup(e.target.value); }}
          className="px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white max-w-[220px]">
          <option value="">{tr("All groups")}</option>
          {groups.filter((g) => g.isActive).map((g) => (
            <option key={g.id} value={g.id}>{g.name} ({stats?.byGroup[g.id] ?? 0})</option>
          ))}
          <option value="none">{tr("No group ({byGroup})", { byGroup: stats?.byGroup["none"] ?? 0 })}</option>
          {groups.some((g) => !g.isActive) && (
            <optgroup label={tr("Archived")}>
              {groups.filter((g) => !g.isActive).map((g) => (
                <option key={g.id} value={g.id}>{g.name} ({stats?.byGroup[g.id] ?? 0})</option>
              ))}
            </optgroup>
          )}
        </select>
        <button onClick={() => setManaging((v) => !v)}
          className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50">
          <Layers className="w-4 h-4" /> {tr("Groups")}
        </button>
        <button onClick={() => setPanel((v) => (v === "traits" ? null : "traits"))}
          className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50"
          title={tr("Your own characteristics of businesses: parking, Saturday hours, staff…")}>
          <ListChecks className="w-4 h-4" /> {tr("Characteristics")}
        </button>
        <Link href="/prices"
          className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50"
          title={tr("What you sell, with prices: used in meeting preparation")}>
          <Tags className="w-4 h-4" /> {tr("Price list")}
        </Link>
        <Link href="/prospects/demos"
          className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50"
          title={tr("Example pages for each group, to show to businesses")}>
          <MonitorSmartphone className="w-4 h-4" /> {tr("Demos")}
        </Link>
        <button onClick={() => setPanel((v) => (v === "funnel" ? null : "funnel"))}
          className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50">
          <BarChart3 className="w-4 h-4" /> {tr("Funnel")}
        </button>
        {isManager && (
          <Link href="/prospects/search"
            className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50"
            title={tr("City + kind of business: see on Google what is not in your list yet")}>
            <MapPinned className="w-4 h-4" /> {tr("Find on Google")}
          </Link>
        )}
        {isManager && (
          <button onClick={() => setImporting((v) => !v)}
            className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50">
            <FileUp className="w-4 h-4" /> {tr("Import")}
          </button>
        )}
        {isManager && (
          <button onClick={() => setAdding(true)}
            className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700">
            <Plus className="w-4 h-4" /> {tr("Add business")}
          </button>
        )}
      </div>

      {managing && (
        <GroupsManager groups={groups} canEdit={isManager} onClose={() => setManaging(false)}
          onChanged={() => prospectGroupsService.list().then(setGroups).then(refresh).catch(() => {})} />
      )}

      {panel === "funnel" && <FunnelPanel onClose={() => setPanel(null)} />}
      {panel === "traits" && (
        <TraitsManager groups={groups} canEdit={isManager} onClose={() => setPanel(null)}
          onChanged={() => {
            // A deleted characteristic cannot stay in the filter
            prospectTraitsService.list().then((t) => { setTraits(t); setByTrait((f) => (f && t.some((x) => x.id === f.id) ? f : null)); }).catch(() => {});
            refresh();
          }} />
      )}

      {traits.length > 0 && (
        <TraitFilter traits={traits} value={byTrait} onChange={(f) => { setItems(null); setByTrait(f); }} />
      )}

      {/* Planned meetings, soonest first; past ones still need a summary */}
      {meetings.length > 0 && (
        <div className="bg-violet-50/60 border border-violet-100 rounded-xl px-4 py-2.5 space-y-1">
          {meetings.slice(0, 5).map((m) => {
            const past = new Date(m.startsAt).getTime() < now;
            return (
              <Link key={m.id} href={`/prospects/${m.prospectId}`} className="flex flex-wrap items-center gap-2 text-sm hover:underline">
                <CalendarClock className={`w-4 h-4 ${past ? "text-red-500" : "text-violet-600"}`} />
                <span className={past ? "text-red-700 font-medium" : "text-gray-800 font-medium"}>{israelDateTime(m.startsAt)}</span>
                <span className="text-gray-800">{m.prospectName}</span>
                {m.location && <span className="text-xs text-gray-500">{m.location}</span>}
                {past && <span className="text-xs text-red-600">{tr("— sum it up")}</span>}
              </Link>
            );
          })}
          {meetings.length > 5 && <p className="text-xs text-gray-500">{tr("…and {n} more", { n: meetings.length - 5 })}</p>}
        </div>
      )}

      {importing && (
        <ImportDialog groups={groups} onClose={() => setImporting(false)}
          onImported={() => { setFilter({ kind: "all" }); refresh(); }} />
      )}

      {adding && (
        <ProspectForm groups={groups} defaultGroupId={group && group !== "none" && groups.find((g) => g.id === group)?.isActive ? group : undefined}
          onCancel={() => setAdding(false)}
          onSaved={() => { setAdding(false); setFilter({ kind: "all" }); refresh(); }} />
      )}

      {/* Funnel: click a stage to see its businesses */}
      <div className="flex gap-1 overflow-x-auto pb-1">
        <button onClick={() => { setItems(null); setFilter({ kind: "all" }); }} className={chip(filter.kind === "all")}>
          {tr("All {x}", { x: stats ? `(${stats.total})` : "" })}
        </button>
        <button onClick={() => { setItems(null); setFilter({ kind: "due" }); }}
          className={`${chip(filter.kind === "due")} ${filter.kind !== "due" && stats?.followUpsDue ? "text-red-600 font-medium" : ""}`}>
          {tr("Follow up now {x}", { x: stats ? `(${stats.followUpsDue})` : "" })}
        </button>
        <button onClick={() => { setItems(null); setFilter({ kind: "unscored" }); }} className={chip(filter.kind === "unscored")}
          title={tr("Businesses without a score yet (not the same as a score of 0)")}>
          {tr("Not scored {x}", { x: stats ? `(${stats.unscored ?? 0})` : "" })}
        </button>
        <button onClick={() => { setItems(null); setFilter({ kind: "meetings" }); }} className={chip(filter.kind === "meetings")}
          title={tr("Businesses with a planned meeting")}>
          {tr("Meetings {x}", { x: stats ? `(${stats.openMeetings ?? 0})` : "" })}
        </button>
        {STATUSES.map((s) => (
          <button key={s} onClick={() => { setItems(null); setFilter({ kind: "status", status: s }); }}
            className={chip(filter.kind === "status" && filter.status === s)}>
            {tr(STATUS_LABEL[s])} {stats ? `(${stats.byStatus[s] ?? 0})` : ""}
          </button>
        ))}
        <button onClick={() => { setItems(null); setFilter({ kind: "doNotContact" }); }} className={chip(filter.kind === "doNotContact")}
          title={tr("They asked not to be contacted")}>
          {tr("Do not contact {x}", { x: stats ? `(${stats.doNotContact ?? 0})` : "" })}
        </button>
      </div>

      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}

      {items === null ? (
        <div className="flex justify-center py-12"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>
      ) : items.length === 0 ? (
        <div className="text-center py-12 px-4 text-sm text-gray-500 bg-white rounded-xl border border-gray-100 space-y-1">
          <p>{tr("No businesses here yet.")}</p>
          {isManager && filter.kind === "all" && (
            <p>{tr("Find a business on Google Maps or B144, then press “Add business” (or “Import” for a whole CSV list) — the site is checked and a message drafted for you.")}</p>
          )}
        </div>
      ) : (
        <div className="space-y-3">
          {items.map((p) => (
            <ProspectCard key={p.id} prospect={p} groups={groups} now={now} canEdit={isManager} onChanged={changed} onRemoved={removed} />
          ))}
        </div>
      )}
    </div>
  );
}

/** Filter the list by one characteristic: who has it, who does not, who is not checked yet. */
function TraitFilter({ traits, value, onChange }: {
  traits: ProspectTrait[];
  value: { id: string; value: string } | null;
  onChange: (f: { id: string; value: string } | null) => void;
}) {
  useLang();
  const trait = traits.find((t) => t.id === value?.id);
  const choices: [string, string][] = [["not_checked", tr("Not checked")], ["checked", tr("Checked")]];
  if (trait?.kind === "yes_no") choices.push(["yes", tr("Yes")], ["no", tr("No")]);
  if (trait?.kind === "choice") choices.push(...trait.options.map((o): [string, string] => [o, o]));
  const select = "px-3 py-1.5 text-sm border border-gray-200 rounded-lg bg-white max-w-[260px]";
  return (
    <div className="flex flex-wrap items-center gap-2 text-sm">
      <span className="text-gray-500">{tr("Characteristic")}</span>
      <select className={select} value={value?.id ?? ""}
        onChange={(e) => onChange(e.target.value ? { id: e.target.value, value: "not_checked" } : null)}>
        <option value="">{tr("Any")}</option>
        {traits.map((t) => (
          <option key={t.id} value={t.id}>{tr("{name}{x} — checked {checked}/{applies}", { name: t.name, x: t.groupName ? ` (${t.groupName})` : "", checked: t.checked, applies: t.applies })}</option>
        ))}
      </select>
      {value && (
        <select className={select} value={value.value} onChange={(e) => onChange({ id: value.id, value: e.target.value })}>
          {choices.map(([v, label]) => <option key={v} value={v}>{label}</option>)}
        </select>
      )}
    </div>
  );
}
