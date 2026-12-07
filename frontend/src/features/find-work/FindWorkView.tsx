"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import {
  Briefcase, Check, ExternalLink, Loader2, Mail, RefreshCw, Search, Send, Settings2, Star, ThumbsDown, X,
} from "lucide-react";
import {
  findWorkService, type FindWorkSettings, type JobLead, type JobLeadSort, type JobLeadStatus, type JobMailbox,
} from "@/services/findWork.service";
import { apiError } from "@/services/projects.service";
import { useAuth } from "@/lib/auth-context";

type Tab = "active" | JobLeadStatus;

const TABS: { label: string; value: Tab }[] = [
  { label: "All open", value: "active" },
  { label: "New", value: "New" },
  { label: "Interesting", value: "Interesting" },
  { label: "Applied", value: "Applied" },
  { label: "Skipped", value: "Skipped" },
];

const SORTS: { label: string; value: JobLeadSort }[] = [
  { label: "Newest found", value: "found" },
  { label: "Newest posted", value: "posted" },
  { label: "Best score", value: "score" },
  { label: "Fewest bids", value: "bids" },
  { label: "Largest budget", value: "budget" },
];

const STATUS_STYLE: Record<JobLeadStatus, string> = {
  New: "bg-indigo-50 text-indigo-700",
  Interesting: "bg-amber-50 text-amber-700",
  Applied: "bg-emerald-50 text-emerald-700",
  Skipped: "bg-gray-100 text-gray-500",
};

function scoreStyle(score: number) {
  if (score >= 75) return "bg-emerald-100 text-emerald-800";
  if (score >= 60) return "bg-lime-100 text-lime-800";
  if (score >= 40) return "bg-amber-100 text-amber-800";
  return "bg-gray-100 text-gray-600";
}

/** Green when few have bid yet, red when the listing is crowded. Same steps as the score (LeadScorer.cs). */
function bidsStyle(bids: number | null) {
  if (bids === null) return "bg-gray-100 text-gray-500";
  if (bids <= 5) return "bg-emerald-100 text-emerald-800";
  if (bids <= 15) return "bg-lime-100 text-lime-800";
  if (bids <= 25) return "bg-yellow-100 text-yellow-800";
  if (bids <= 40) return "bg-amber-100 text-amber-800";
  if (bids <= 80) return "bg-orange-100 text-orange-800";
  if (bids <= 150) return "bg-red-100 text-red-700";
  return "bg-red-600 text-white";
}

function ago(iso: string, now: number) {
  const mins = Math.max(1, Math.floor((now - new Date(iso).getTime()) / 60000));
  if (mins < 60) return `${mins} min ago`;
  const hours = Math.floor(mins / 60);
  return hours < 48 ? `${hours} h ago` : `${Math.floor(hours / 24)} days ago`;
}

/** Client search: listings found on freelance platforms, scored against the search settings. */
export function FindWorkView() {
  const { isManager } = useAuth();
  const [tab, setTab] = useState<Tab>("active");
  const [leads, setLeads] = useState<JobLead[] | null>(null);
  const [settings, setSettings] = useState<FindWorkSettings | null>(null);
  const [now, setNow] = useState(0);
  const [running, setRunning] = useState(false);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [showSettings, setShowSettings] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const [query, setQuery] = useState("");   // what is typed
  const [search, setSearch] = useState(""); // what is searched, 300 ms after typing stops
  const [sort, setSort] = useState<JobLeadSort>("found");
  const [source, setSource] = useState("");          // "" = every platform
  const [sources, setSources] = useState<string[]>([]);

  useEffect(() => {
    const t = setTimeout(() => setSearch(query.trim()), 300);
    return () => clearTimeout(t);
  }, [query]);

  const load = useCallback(async (which: Tab, text: string, order: JobLeadSort, from: string) => {
    try {
      const [list, s, platforms] = await Promise.all([
        findWorkService.list(which === "active" ? undefined : which, text, order, from),
        findWorkService.settings(),
        findWorkService.sources(),
      ]);
      setLeads(list);
      setSettings(s);
      setSources(platforms);
      setNow(Date.now());
    } catch (e) {
      setError(apiError(e, "Failed to load listings."));
    }
  }, []);

  useEffect(() => {
    let cancelled = false;
    Promise.all([
      findWorkService.list(tab === "active" ? undefined : tab, search, sort, source),
      findWorkService.settings(),
      findWorkService.sources(),
    ]).then(([list, s, platforms]) => {
      if (cancelled) return;
      setLeads(list);
      setSettings(s);
      setSources(platforms);
      setNow(Date.now());
    }).catch((e) => { if (!cancelled) setError(apiError(e, "Failed to load listings.")); });
    return () => { cancelled = true; };
  }, [tab, search, sort, source]);

  async function runNow() {
    setRunning(true);
    setError("");
    setMessage("");
    try {
      const r = await findWorkService.run();
      setMessage(r.added === 0
        ? `Checked ${r.fetched} listings — nothing new that fits.`
        : `Checked ${r.fetched} listings — ${r.added} new${r.notified ? `, ${r.notified} sent to Telegram` : ""}.`);
      await load(tab, search, sort, source);
    } catch (e) {
      setError(apiError(e, "Search failed."));
    } finally {
      setRunning(false);
    }
  }

  async function act(lead: JobLead, action: () => Promise<JobLead>) {
    setBusyId(lead.id);
    setError("");
    try {
      const updated = await action();
      setLeads((list) => (list ?? [])
        .map((l) => (l.id === updated.id ? updated : l))
        .filter((l) => (tab === "active" ? l.status !== "Skipped" : l.status === tab)));
    } catch (e) {
      setError(apiError(e, "Could not update the listing."));
    } finally {
      setBusyId(null);
    }
  }

  return (
    <div className="space-y-4 max-w-5xl">
      {/* Status of the automatic search */}
      <div className="flex flex-wrap items-center gap-3 bg-white border border-gray-100 rounded-xl p-4">
        <div className="flex items-center gap-2 min-w-0 flex-1">
          <Search className="w-5 h-5 text-indigo-500 shrink-0" />
          <div className="min-w-0">
            <p className="text-sm font-medium text-gray-900">
              Freelancer.com, Himalayas, Jobicy, We Work Remotely, Hacker News, your mailbox ·{" "}
              {settings?.enabled ? "checked automatically" : "automatic search is off"}
            </p>
            <p className="text-xs text-gray-500 truncate">
              {settings?.lastRunAt
                ? `Last check ${ago(settings.lastRunAt, now)}: ${settings.lastRunSummary ?? ""}`
                : "Not checked yet"}
              {settings?.lastError && <span className="text-red-600"> · {settings.lastError}</span>}
            </p>
          </div>
        </div>
        {isManager && (
          <>
            <button onClick={() => setShowSettings((v) => !v)}
              className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50">
              <Settings2 className="w-4 h-4" /> Settings
            </button>
            <button onClick={runNow} disabled={running}
              className="inline-flex items-center gap-1.5 px-3 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
              {running ? <Loader2 className="w-4 h-4 animate-spin" /> : <RefreshCw className="w-4 h-4" />} Check now
            </button>
          </>
        )}
      </div>

      {message && <p className="text-sm text-emerald-700 bg-emerald-50 rounded-lg px-3 py-2">{message}</p>}
      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}

      {showSettings && settings && (
        <SettingsForm initial={settings} onSaved={(s) => { setSettings(s); setShowSettings(false); setMessage("Search settings saved."); }}
          onCancel={() => setShowSettings(false)} />
      )}
      {showSettings && isManager && <MailboxCard now={now} onRead={() => load(tab, search, sort, source)} />}

      <div className="flex flex-wrap items-center gap-2">
        <div className="flex gap-1 overflow-x-auto">
          {TABS.map((t) => (
            <button key={t.value} onClick={() => { setTab(t.value); setLeads(null); }}
              className={`px-3 py-1.5 text-sm rounded-lg whitespace-nowrap ${tab === t.value ? "bg-indigo-600 text-white" : "text-gray-600 hover:bg-gray-100"}`}>
              {t.label}
            </button>
          ))}
        </div>
        {sources.length > 1 && (
          <select value={source} onChange={(e) => setSource(e.target.value)} aria-label="Platform"
            className="ml-auto px-2 py-1.5 text-sm bg-white border border-gray-200 rounded-lg text-gray-700 focus:outline-none focus:ring-2 focus:ring-indigo-500">
            <option value="">All platforms</option>
            {sources.map((s) => <option key={s} value={s}>{s}</option>)}
          </select>
        )}
        <select value={sort} onChange={(e) => setSort(e.target.value as JobLeadSort)} aria-label="Sort listings"
          className={`${sources.length > 1 ? "" : "ml-auto "}px-2 py-1.5 text-sm bg-white border border-gray-200 rounded-lg text-gray-700 focus:outline-none focus:ring-2 focus:ring-indigo-500`}>
          {SORTS.map((s) => <option key={s.value} value={s.value}>{s.label}</option>)}
        </select>
        <div className="relative w-full sm:w-72">
          <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-4 h-4 text-gray-400" />
          <input type="text" role="searchbox" value={query} onChange={(e) => setQuery(e.target.value)}
            placeholder="Search found listings…" aria-label="Search found listings"
            className="w-full pl-8 pr-8 py-1.5 text-sm bg-white border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500" />
          {query && (
            <button onClick={() => setQuery("")} aria-label="Clear search"
              className="absolute right-2 top-1/2 -translate-y-1/2 text-gray-400 hover:text-gray-600">
              <X className="w-4 h-4" />
            </button>
          )}
        </div>
      </div>

      {search && leads !== null && (
        <p className="text-xs text-gray-500">
          {leads.length === 0 ? "Nothing" : `${leads.length} ${leads.length === 1 ? "listing" : "listings"}`} found for “{search}”
          {tab !== "active" && ` in ${tab}`}.
        </p>
      )}

      {leads === null ? (
        <div className="flex justify-center py-12"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>
      ) : leads.length === 0 ? (
        <div className="text-center py-12 text-sm text-gray-500 bg-white rounded-xl border border-gray-100">
          {search
            ? "No found listings match the search. Words are looked up in the title, description and skills."
            : <>No listings here yet. {isManager && tab === "active" && "Press “Check now” or wait for the next automatic check."}</>}
        </div>
      ) : (
        <div className="space-y-3">
          {leads.map((lead) => (
            <LeadCard key={lead.id} lead={lead} now={now} canEdit={isManager} busy={busyId === lead.id}
              onStatus={(s) => act(lead, () => findWorkService.setStatus(lead.id, s))}
              onOrder={() => act(lead, () => findWorkService.createOrder(lead.id))} />
          ))}
        </div>
      )}
    </div>
  );
}

interface LeadCardProps {
  lead: JobLead;
  now: number;
  canEdit: boolean;
  busy: boolean;
  onStatus: (s: JobLeadStatus) => void;
  onOrder: () => void;
}

function LeadCard({ lead, now, canEdit, busy, onStatus, onOrder }: LeadCardProps) {
  const [open, setOpen] = useState(false);
  const description = lead.description ?? "";
  return (
    <div className="bg-white border border-gray-100 rounded-xl p-4 hover:border-indigo-200 transition-colors">
      <div className="flex items-start gap-3">
        <span className={`shrink-0 inline-flex items-center gap-1 px-2 py-1 rounded-lg text-sm font-semibold ${scoreStyle(lead.score)}`}
          title="How well the listing fits the search settings (0–100)">
          <Star className="w-3.5 h-3.5" />{lead.score}
        </span>
        <div className="flex-1 min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <a href={lead.url} target="_blank" rel="noopener noreferrer"
              className="text-sm font-semibold text-gray-900 hover:text-indigo-600 break-words">
              {lead.title}
            </a>
            <span className={`text-xs px-2 py-0.5 rounded-full ${STATUS_STYLE[lead.status]}`}>{lead.status}</span>
            {lead.notifiedAt && <span title="Sent to Telegram"><Send className="w-3.5 h-3.5 text-sky-500" /></span>}
          </div>
          <p className="text-xs text-gray-500 mt-1">
            {lead.source} · {lead.budgetText} ·{" "}
            <span className={`inline-block px-1.5 py-0.5 rounded font-semibold ${bidsStyle(lead.bidCount)}`}
              title={lead.bidCount === null
                ? "This job board does not show how many have applied"
                : "Bids so far: the fewer, the better the chance"}>
              {lead.bidCount === null ? "bids not shown" : `${lead.bidCount} ${lead.bidCount === 1 ? "bid" : "bids"}`}
            </span>{" "}
            · posted {ago(lead.postedAt, now)}
          </p>
          {lead.scoreReasons && <p className="text-xs text-gray-600 mt-1">{lead.scoreReasons}</p>}
          {description && (
            <p className={`text-sm text-gray-700 mt-2 whitespace-pre-line ${open ? "" : "line-clamp-3"}`}>
              {description}
            </p>
          )}
          {description.length > 240 && (
            <button onClick={() => setOpen((v) => !v)} className="text-xs text-indigo-600 hover:underline mt-1">
              {open ? "Less" : "More"}
            </button>
          )}
          {lead.skills && <p className="text-xs text-gray-400 mt-2">{lead.skills}</p>}

          <div className="flex flex-wrap items-center gap-2 mt-3">
            <a href={lead.url} target="_blank" rel="noopener noreferrer"
              className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50">
              <ExternalLink className="w-3.5 h-3.5" /> Open listing
            </a>
            {lead.projectId ? (
              <Link href={`/projects/${lead.projectId}`}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg bg-indigo-50 text-indigo-700 hover:bg-indigo-100">
                <Briefcase className="w-3.5 h-3.5" /> Open order
              </Link>
            ) : canEdit && (
              <button onClick={onOrder} disabled={busy}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
                <Briefcase className="w-3.5 h-3.5" /> Create order
              </button>
            )}
            {canEdit && lead.status !== "Interesting" && lead.status !== "Applied" && (
              <button onClick={() => onStatus("Interesting")} disabled={busy}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border border-amber-200 text-amber-700 hover:bg-amber-50 disabled:opacity-60">
                <Star className="w-3.5 h-3.5" /> Interesting
              </button>
            )}
            {canEdit && lead.status !== "Applied" && (
              <button onClick={() => onStatus("Applied")} disabled={busy}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border border-emerald-200 text-emerald-700 hover:bg-emerald-50 disabled:opacity-60">
                <Check className="w-3.5 h-3.5" /> I applied
              </button>
            )}
            {canEdit && lead.status !== "Skipped" ? (
              <button onClick={() => onStatus("Skipped")} disabled={busy}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg text-gray-500 hover:bg-gray-100 disabled:opacity-60">
                <ThumbsDown className="w-3.5 h-3.5" /> Skip
              </button>
            ) : canEdit && (
              <button onClick={() => onStatus("New")} disabled={busy}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg text-gray-500 hover:bg-gray-100 disabled:opacity-60">
                <X className="w-3.5 h-3.5" /> Restore
              </button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

function SettingsForm({ initial, onSaved, onCancel }: {
  initial: FindWorkSettings;
  onSaved: (s: FindWorkSettings) => void;
  onCancel: () => void;
}) {
  const [s, setS] = useState(initial);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const set = <K extends keyof FindWorkSettings>(key: K, value: FindWorkSettings[K]) => setS((x) => ({ ...x, [key]: value }));

  async function save(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError("");
    try {
      onSaved(await findWorkService.saveSettings(s));
    } catch (err) {
      setError(apiError(err, "Could not save the settings."));
    } finally {
      setSaving(false);
    }
  }

  const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500";
  const label = "block text-xs font-medium text-gray-600 mb-1";
  return (
    <form onSubmit={save} className="bg-white border border-gray-100 rounded-xl p-4 space-y-4">
      <label className="flex items-center gap-2 text-sm text-gray-800">
        <input type="checkbox" checked={s.enabled} onChange={(e) => set("enabled", e.target.checked)} />
        Check automatically: Freelancer.com every 15 minutes, job boards every 1–3 hours
      </label>
      <div className="grid gap-4 sm:grid-cols-3">
        <div>
          <label className={label}>Platform skills (one per line)</label>
          <textarea rows={8} className={input} value={s.skills} onChange={(e) => set("skills", e.target.value)} />
        </div>
        <div>
          <label className={label}>Keywords in the title or text</label>
          <textarea rows={8} className={input} value={s.keywords} onChange={(e) => set("keywords", e.target.value)} />
        </div>
        <div>
          <label className={label}>Stop words (listing is hidden)</label>
          <textarea rows={8} className={input} value={s.stopWords} onChange={(e) => set("stopWords", e.target.value)} />
        </div>
      </div>
      <div className="grid gap-4 grid-cols-2 sm:grid-cols-4">
        <div>
          <label className={label}>Min fixed budget, $</label>
          <input type="number" min={0} className={input} value={s.minBudgetUsd} onChange={(e) => set("minBudgetUsd", Number(e.target.value))} />
        </div>
        <div>
          <label className={label}>Min hourly rate, $</label>
          <input type="number" min={0} className={input} value={s.minHourlyUsd} onChange={(e) => set("minHourlyUsd", Number(e.target.value))} />
        </div>
        <div>
          <label className={label}>Max bids already</label>
          <input type="number" min={1} max={1000} className={input} value={s.maxBids} onChange={(e) => set("maxBids", Number(e.target.value))} />
        </div>
        <div>
          <label className={label}>Max age, hours</label>
          <input type="number" min={1} max={720} className={input} value={s.maxAgeHours} onChange={(e) => set("maxAgeHours", Number(e.target.value))} />
        </div>
      </div>
      <div className="flex flex-wrap items-center gap-4">
        <label className="flex items-center gap-2 text-sm text-gray-800">
          <input type="checkbox" checked={s.notifyTelegram} onChange={(e) => set("notifyTelegram", e.target.checked)} />
          Telegram alert for new listings with score at least
        </label>
        <input type="number" min={0} max={100} className={input.replace("w-full", "w-20")} value={s.notifyMinScore}
          onChange={(e) => set("notifyMinScore", Number(e.target.value))} />
      </div>
      {error && <p className="text-sm text-red-700">{error}</p>}
      <div className="flex gap-2">
        <button type="submit" disabled={saving}
          className="px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
          {saving ? "Saving…" : "Save"}
        </button>
        <button type="button" onClick={onCancel} className="px-4 py-2 text-sm rounded-lg text-gray-600 hover:bg-gray-100">Cancel</button>
      </div>
    </form>
  );
}

/**
 * The user's own mailbox for job-alert emails (Guru, PeoplePerHour, Upwork…). Only this user sees it.
 * The app password is stored encrypted and never shown again.
 */
function MailboxCard({ now, onRead }: { now: number; onRead: () => void }) {
  const [box, setBox] = useState<JobMailbox | null>(null);
  const [address, setAddress] = useState("");
  const [password, setPassword] = useState("");
  const [enabled, setEnabled] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    findWorkService.mailbox().then((b) => {
      setBox(b);
      setAddress(b.address ?? "");
      setEnabled(b.connected ? b.enabled : true);
    }).catch((err) => setError(apiError(err, "Could not load the mailbox.")));
  }, []);

  async function run(action: () => Promise<JobMailbox | void>, after?: () => void) {
    setBusy(true);
    setError("");
    try {
      const b = await action();
      if (b) setBox(b);
      after?.();
    } catch (err) {
      setError(apiError(err, "Could not save the mailbox."));
    } finally {
      setBusy(false);
    }
  }

  const save = (e: React.FormEvent) => {
    e.preventDefault();
    run(async () => {
      await findWorkService.saveMailbox(address.trim(), password, enabled);
      return findWorkService.checkMailbox();
    }, () => { setPassword(""); onRead(); });
  };
  const disconnect = () => {
    if (!confirm("Disconnect this mailbox? The saved app password is deleted.")) return;
    run(async () => {
      await findWorkService.deleteMailbox();
      setAddress("");
      setPassword("");
      return findWorkService.mailbox();
    });
  };

  const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500";
  const label = "block text-xs font-medium text-gray-600 mb-1";
  if (!box) return error ? <p className="text-sm text-red-700">{error}</p> : null;
  return (
    <form onSubmit={save} className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div className="flex items-start gap-2">
        <Mail className="w-5 h-5 text-indigo-500 shrink-0 mt-0.5" />
        <div>
          <p className="text-sm font-medium text-gray-900">My mailbox for job alerts</p>
          <p className="text-xs text-gray-500">
            Emails from Guru, PeoplePerHour and Upwork in this mailbox become listings here, scored with your settings.
            Only you see this mailbox and its listings. Use a Gmail address with 2-step verification and an app password
            (Google account → Security → App passwords). The mailbox is only read: nothing is marked, moved or deleted.
          </p>
        </div>
      </div>
      {!box.serverReady && (
        <p className="text-sm text-amber-800 bg-amber-50 rounded-lg px-3 py-2">
          The server has no encryption key for mailbox passwords yet (MAIL_SECRET_KEY), so a mailbox cannot be connected.
        </p>
      )}
      <div className="grid gap-3 sm:grid-cols-2">
        <div>
          <label className={label}>Mailbox address</label>
          <input type="email" required className={input} value={address} placeholder="name.jobs@gmail.com"
            onChange={(e) => setAddress(e.target.value)} autoComplete="off" />
        </div>
        <div>
          <label className={label}>App password {box.hasPassword && "(saved — leave empty to keep it)"}</label>
          <input type="password" className={input} value={password} placeholder={box.hasPassword ? "••••••••••••••••" : "16 letters from Google"}
            onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" />
        </div>
      </div>
      <label className="flex items-center gap-2 text-sm text-gray-800">
        <input type="checkbox" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
        Read this mailbox with every search
      </label>
      {box.connected && (
        <p className="text-xs text-gray-500">
          {box.lastCheckedAt ? `Last read ${ago(box.lastCheckedAt, now)}` : "Not read yet"}
          {box.lastResult && !box.lastError && `: ${box.lastResult}`}
          {box.lastError && <span className="text-red-600"> · {box.lastError}</span>}
        </p>
      )}
      {error && <p className="text-sm text-red-700">{error}</p>}
      <div className="flex flex-wrap gap-2">
        <button type="submit" disabled={busy || !box.serverReady}
          className="inline-flex items-center gap-1.5 px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
          {busy && <Loader2 className="w-4 h-4 animate-spin" />} {box.connected ? "Save and read now" : "Connect and read now"}
        </button>
        {box.connected && (
          <button type="button" onClick={disconnect} disabled={busy}
            className="px-4 py-2 text-sm rounded-lg text-red-600 hover:bg-red-50">Disconnect</button>
        )}
      </div>
    </form>
  );
}
