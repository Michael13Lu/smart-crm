"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import {
  Briefcase, Plus, Target, Timer, Wallet, Gauge, LayoutGrid, Table2, Search, HelpCircle, CalendarClock,
} from "lucide-react";
import { tr, useLang, ltr } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { projectsService, apiError } from "@/services/projects.service";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { useAuth } from "@/lib/auth-context";
import { formatDate, formatHours, formatMoney } from "@/lib/utils";
import { ProjectFormModal } from "./ProjectFormModal";
import { NA, PROJECT_STATUSES } from "./constants";
import type { CurrencyMoney, ProjectInsights, ProjectStatus, ProjectSummary } from "@/types";

type View = "board" | "table";
type PaymentFilter = "all" | "awaiting" | "unpaid" | "paid";

function Stat({ icon: Icon, label, value, hint }: {
  icon: typeof Briefcase; label: string; value: string; hint?: string;
}) {
  return (
    <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-4">
      <div className="flex items-center gap-2 text-xs font-medium text-gray-500">
        <Icon className="w-4 h-4 text-indigo-500" />
        {label}
      </div>
      <p className="text-lg sm:text-xl font-bold text-gray-900 mt-2">{value}</p>
      {hint && <p className="text-[11px] text-gray-400 mt-0.5">{hint}</p>}
    </div>
  );
}

function pct(v?: number | null, signed = false) {
  if (v === null || v === undefined) return "—";
  return ltr(`${signed && v > 0 ? "+" : ""}${v}%`);
}

/** Budget from the listing: "30–250 USD", "5,000 ILS" or "not specified". */
/** "₪6,000 · $180" — each currency separately, never converted or summed. */
function perCurrency(rows: CurrencyMoney[] | undefined, pick: (m: CurrencyMoney) => number, empty = "—") {
  const list = (rows ?? []).filter((m) => pick(m) !== 0 || rows!.length === 1);
  return list.length ? list.map((m) => formatMoney(pick(m), m.currency)).join(" · ") : empty;
}

export function budgetText(p: Pick<ProjectSummary, "clientBudget" | "clientBudgetMax" | "currency">) {
  const { clientBudget: from, clientBudgetMax: to, currency } = p;
  if (from == null && to == null) return tr(NA);
  if (from != null && to != null && to !== from) return ltr(`${formatMoney(from, currency)}–${formatMoney(to, currency)}`);
  return formatMoney(from ?? to, currency);
}

function isOverdue(date?: string | null) {
  return !!date && new Date(date) < new Date();
}

function NearestDate({ p }: { p: ProjectSummary }) {
  useLang();
  if (!p.nearestDate) return null;
  const overdue = isOverdue(p.nearestDate.date);
  return (
    <span className={`inline-flex items-center gap-1 text-[11px] ${overdue ? "text-red-600 font-medium" : "text-gray-500"}`}>
      <CalendarClock className="w-3 h-3" />
      {trServer(p.nearestDate.label)}: {formatDate(p.nearestDate.date)}{overdue ? ` · ${tr("overdue")}` : ""}
    </span>
  );
}

// ── Board card: status column + next step + nearest date, nothing more ──
function BoardCard({ p, draggable }: { p: ProjectSummary; draggable: boolean }) {
  useLang();
  return (
    <Link
      href={`/projects/${p.id}`}
      draggable={draggable}
      onDragStart={(e) => { e.dataTransfer.setData("text/project-id", p.id); e.dataTransfer.effectAllowed = "move"; }}
      className="block bg-white rounded-xl border border-gray-100 p-3 shadow-sm hover:shadow-md hover:border-indigo-200 transition"
    >
      <p className="text-sm font-semibold text-gray-900 leading-snug">{p.title}</p>
      <p className="text-[11px] text-gray-400 mt-0.5">
        {p.lead?.name ?? tr("client not specified")}{p.platform ? ` · ${tr(p.platform)}` : ""}
      </p>
      <p className={`text-xs mt-2 ${p.nextAction ? "text-gray-700" : "text-amber-600"}`}>
        → {p.nextAction ?? tr("no next action")}
      </p>
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1 mt-2">
        <NearestDate p={p} />
        {p.metrics.openQuestions > 0 && (
          <span className="inline-flex items-center gap-1 text-[11px] text-amber-700">
            <HelpCircle className="w-3 h-3" /> {tr("{openQuestions} open", { openQuestions: p.metrics.openQuestions })}
          </span>
        )}
      </div>
    </Link>
  );
}

function Board({ projects, canEdit, onMove }: {
  projects: ProjectSummary[]; canEdit: boolean; onMove: (id: string, status: ProjectStatus) => void;
}) {
  const [over, setOver] = useState<ProjectStatus | null>(null);
  return (
    <div className="flex gap-3 overflow-x-auto pb-3 -mx-4 px-4 sm:mx-0 sm:px-0 snap-x">
      {PROJECT_STATUSES.map((col) => {
        const items = projects.filter((p) => p.status === col.value);
        return (
          <div
            key={col.value}
            onDragOver={(e) => { if (canEdit) { e.preventDefault(); setOver(col.value); } }}
            onDragLeave={() => setOver(null)}
            onDrop={(e) => {
              e.preventDefault();
              setOver(null);
              const id = e.dataTransfer.getData("text/project-id");
              if (id) onMove(id, col.value);
            }}
            className={`snap-start shrink-0 w-[78vw] sm:w-64 rounded-2xl bg-gray-50 border transition-colors ${
              over === col.value ? "border-indigo-300 bg-indigo-50/40" : "border-gray-100"
            }`}
          >
            <div className="flex items-center justify-between px-3 py-2.5">
              <span className={`text-xs font-semibold px-2 py-0.5 rounded-full ${col.column}`}>{tr(col.short)}</span>
              <span className="text-xs text-gray-400">{items.length}</span>
            </div>
            <div className="px-2 pb-2 space-y-2 min-h-16">
              {items.map((p) => <BoardCard key={p.id} p={p} draggable={canEdit} />)}
            </div>
          </div>
        );
      })}
    </div>
  );
}

export function ProjectsList() {
  useLang();
  const router = useRouter();
  const { isManager } = useAuth();
  const [projects, setProjects] = useState<ProjectSummary[] | null>(null);
  const [insights, setInsights] = useState<ProjectInsights | null>(null);
  const [view, setView] = useState<View>("board");
  const [search, setSearch] = useState("");
  const [payment, setPayment] = useState<PaymentFilter>("all");
  /** Cut-off timestamp for "due within 7 days", or null when the filter is off. */
  const [dueSoon, setDueSoon] = useState<number | null>(null);
  const [showClosed, setShowClosed] = useState(false);
  const [createOpen, setCreateOpen] = useState(false);
  const [error, setError] = useState("");

  function load() {
    projectsService.getAll().then(setProjects).catch(() => setProjects([]));
    projectsService.getInsights().then(setInsights).catch(() => {});
  }
  useEffect(load, []);

  async function move(id: string, status: ProjectStatus) {
    const p = projects?.find((x) => x.id === id);
    if (!p || p.status === status) return;
    setError("");
    setProjects((list) => list?.map((x) => (x.id === id ? { ...x, status } : x)) ?? null); // optimistic
    try {
      await projectsService.setStatus(id, status);
      load();
    } catch (e) {
      setError(apiError(e, tr("Could not change the status.")));
      load();
    }
  }

  const visible = useMemo(() => {
    if (!projects) return [];
    const q = search.trim().toLowerCase();
    return projects.filter((p) => {
      if (!showClosed && (p.status === "Lost" || (view === "table" && p.status === "Paid"))) return false;
      if (q && ![p.title, p.lead?.name, p.lead?.company, p.nextAction, p.platform]
        .some((v) => v?.toLowerCase().includes(q))) return false;
      if (dueSoon != null && !(p.nearestDate && new Date(p.nearestDate.date).getTime() <= dueSoon)) return false;
      if (payment === "awaiting" && p.status !== "Delivered") return false;
      if (payment === "paid" && p.status !== "Paid") return false;
      if (payment === "unpaid" && !(p.paidAmount == null || (p.agreedPrice != null && p.paidAmount < p.agreedPrice))) return false;
      return true;
    });
  }, [projects, search, payment, dueSoon, showClosed, view]);

  return (
    <div className="space-y-5">
      {/* How well we sell and estimate */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 sm:gap-4">
        <Stat icon={Target} label={tr("Win rate")} value={pct(insights?.winRatePercent)}
          hint={insights ? tr("{bidsWon} won · {bidsLost} lost", { bidsWon: insights.bidsWon, bidsLost: insights.bidsLost }) : undefined} />
        <Stat icon={Timer} label={tr("Estimate accuracy")} value={pct(insights?.avgHoursVariancePercent, true)}
          hint={tr("Actual vs planned hours (finished work)")} />
        <Stat icon={Gauge} label={tr("Real hourly rate")}
          value={perCurrency(insights?.money.filter((m) => m.avgEffectiveHourlyRate != null), (m) => m.avgEffectiveHourlyRate!)}
          hint={tr("Price ÷ actual hours (finished work)")} />
        <Stat icon={Wallet} label={tr("Received")} value={perCurrency(insights?.money, (m) => m.received)}
          hint={insights ? tr("{money} awaiting payment", { money: perCurrency(insights.money.filter((m) => m.awaitingPayment > 0), (m) => m.awaitingPayment, tr("nothing")) }) : undefined} />
      </div>

      {/* Toolbar */}
      <div className="flex flex-wrap items-center gap-2">
        <div className="relative flex-1 min-w-[180px]">
          <Search className="w-4 h-4 text-gray-400 absolute start-3 top-1/2 -translate-y-1/2" />
          <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder={tr("Search client, title, next step…")}
            className="w-full ps-9 pe-3 py-2 rounded-xl border border-gray-200 bg-white text-sm focus:outline-none focus:ring-2 focus:ring-indigo-500" />
        </div>
        <select value={payment} onChange={(e) => setPayment(e.target.value as PaymentFilter)}
          className="px-3 py-2 rounded-xl border border-gray-200 bg-white text-sm text-gray-700">
          <option value="all">{tr("Payment: all")}</option>
          <option value="awaiting">{tr("Awaiting payment")}</option>
          <option value="unpaid">{tr("Not fully paid")}</option>
          <option value="paid">{tr("Paid")}</option>
        </select>
        <label className="flex items-center gap-1.5 text-sm text-gray-600 px-2">
          <input type="checkbox" checked={dueSoon != null} onChange={(e) => setDueSoon(e.target.checked ? Date.now() + 7 * 86400000 : null)} /> {tr("Due ≤ 7 days")}
        </label>
        <label className="flex items-center gap-1.5 text-sm text-gray-600 px-2">
          <input type="checkbox" checked={showClosed} onChange={(e) => setShowClosed(e.target.checked)} /> {tr("Show closed")}
        </label>
        <div className="flex rounded-xl border border-gray-200 bg-white p-0.5">
          {([["board", tr("Board view"), LayoutGrid], ["table", tr("Table view"), Table2]] as const).map(([v, name, Icon]) => (
            <button key={v} onClick={() => setView(v)} aria-label={name}
              className={`p-1.5 rounded-lg ${view === v ? "bg-gray-900 text-surface" : "text-gray-500 hover:bg-gray-100"}`}>
              <Icon className="w-4 h-4" />
            </button>
          ))}
        </div>
        {isManager && (
          <button onClick={() => setCreateOpen(true)}
            className="flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium">
            <Plus className="w-4 h-4" /> {tr("New order")}
          </button>
        )}
      </div>

      {error && <p role="alert" className="text-sm text-red-700 bg-red-50 border border-red-100 px-4 py-2.5 rounded-xl">{error}</p>}

      {projects === null ? (
        <div className="flex gap-3 animate-pulse">
          {[0, 1, 2, 3].map((i) => <div key={i} className="h-48 w-64 bg-gray-100 rounded-2xl" />)}
        </div>
      ) : view === "board" ? (
        <Board projects={visible} canEdit={isManager} onMove={move} />
      ) : visible.length === 0 ? (
        <div className="py-16 text-center text-sm text-gray-400 bg-white rounded-2xl border border-gray-100">
          <Briefcase className="w-8 h-8 mx-auto mb-2 text-gray-300" />
          {tr("Nothing matches.")}
        </div>
      ) : (
        <div className="bg-white rounded-2xl border border-gray-100 shadow-sm overflow-x-auto">
          <table className="w-full text-sm min-w-[760px]">
            <thead>
              <tr className="text-start text-xs text-gray-400 border-b border-gray-100">
                <th className="px-5 py-3 font-medium">{tr("Order")}</th>
                <th className="px-3 py-3 font-medium">{tr("Status")}</th>
                <th className="px-3 py-3 font-medium">{tr("Next step")}</th>
                <th className="px-3 py-3 font-medium text-end">{tr("Agreed / received")}</th>
                <th className="px-3 py-3 font-medium text-end">{tr("Hours plan / actual")}</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((p) => {
                const over = (p.metrics.estimateUsedPercent ?? 0) > 100;
                return (
                  <tr key={p.id} onClick={() => router.push(`/projects/${p.id}`)}
                    className="border-b border-gray-50 last:border-0 hover:bg-gray-50 cursor-pointer align-top">
                    <td className="px-5 py-3">
                      <Link href={`/projects/${p.id}`} className="font-medium text-gray-900 hover:text-indigo-600">{p.title}</Link>
                      <p className="text-xs text-gray-400 mt-0.5">
                        {tr("{name}{x} · budget {p}", { name: p.lead?.name ?? tr("client not specified"), x: p.platform ? ` · ${tr(p.platform)}` : "", p: budgetText(p) })}
                      </p>
                    </td>
                    <td className="px-3 py-3"><StatusBadge type="project" status={p.status} /></td>
                    <td className="px-3 py-3">
                      <p className="text-gray-700">{p.nextAction ?? <span className="text-amber-600">—</span>}</p>
                      <NearestDate p={p} />
                    </td>
                    <td className="px-3 py-3 text-end text-gray-700">
                      {p.agreedPrice != null ? formatMoney(p.agreedPrice, p.currency) : <span className="text-gray-400">{tr(NA)}</span>}
                      <p className="text-[11px] text-gray-400">{p.paidAmount ? tr("{paidAmount} received", { paidAmount: formatMoney(p.paidAmount, p.currency) }) : tr("nothing received")}</p>
                    </td>
                    <td className={`px-3 py-3 text-end ${over ? "text-red-600 font-medium" : "text-gray-600"}`}>
                      {formatHours(p.metrics.estimateHours)} / {formatHours(p.metrics.loggedHours)}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      <ProjectFormModal open={createOpen} onClose={() => setCreateOpen(false)}
        onSaved={(p) => router.push(`/projects/${p.id}`)} />
    </div>
  );
}
