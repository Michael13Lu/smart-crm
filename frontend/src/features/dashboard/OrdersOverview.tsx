"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { AlertTriangle, Briefcase, CalendarClock, ChevronRight, RefreshCw, Wallet, Banknote } from "lucide-react";
import { projectsService } from "@/services/projects.service";
import { reportsService } from "@/services/reports.service";
import { formatDate, formatMoney } from "@/lib/utils";
import type { Agenda, AgendaItem, IncomeReport, ProjectInsights, ProjectSummary } from "@/types";

interface Data {
  orders: ProjectSummary[];
  insights: ProjectInsights;
  agenda: Agenda;
  income: IncomeReport;
  /** Local midnight when the data was loaded: deadlines are counted from it. */
  today: number;
}

const card = "bg-white rounded-2xl border border-gray-100 shadow-sm";

/**
 * Amounts per currency joined with " · " — money is never summed across currencies.
 * Nothing to show: zero in the user's own working currency, not a hard-coded default.
 */
function perCurrency(rows: { currency: string; amount: number }[], fallback: string | undefined): string {
  const shown = rows.filter((r) => r.amount > 0);
  return shown.length ? shown.map((r) => formatMoney(r.amount, r.currency)).join(" · ") : formatMoney(0, fallback);
}

/** The currency most of the user's orders are priced in (a tie goes to the most recently updated order). */
function mainCurrency(orders: { currency: string }[]): string | undefined {
  const counts = new Map<string, number>();
  for (const o of orders) counts.set(o.currency, (counts.get(o.currency) ?? 0) + 1);
  let best: string | undefined;
  for (const [currency, n] of counts) if (best === undefined || n > counts.get(best)!) best = currency;
  return best;
}

/** The dashboard's first screen: work in progress, money and what needs attention — all from orders. */
export function OrdersOverview() {
  const [data, setData] = useState<Data | null>(null);
  const [error, setError] = useState(false);

  function load() {
    setError(false);
    Promise.all([
      projectsService.getAll(),
      projectsService.getInsights(),
      projectsService.getAgenda(),
      reportsService.income(1),
    ])
      .then(([orders, insights, agenda, income]) =>
        setData({ orders, insights, agenda, income, today: new Date().setHours(0, 0, 0, 0) }))
      .catch(() => setError(true));
  }

  // eslint-disable-next-line react-hooks/set-state-in-effect -- loads once on mount
  useEffect(load, []);

  if (error) {
    return (
      <div className="text-sm text-red-700 bg-red-50 border border-red-100 px-4 py-3 rounded-xl flex items-center justify-between">
        Failed to load the overview.
        <button onClick={load} className="flex items-center gap-1 text-xs font-medium"><RefreshCw className="w-3.5 h-3.5" /> Retry</button>
      </div>
    );
  }

  if (!data) {
    return (
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 sm:gap-4">
        {Array(4).fill(0).map((_, i) => <div key={i} className={`${card} h-28 animate-pulse`} />)}
      </div>
    );
  }

  const active = data.orders.filter((o) => o.status === "InProgress" || o.status === "Agreed");
  const dueSoon = active.filter((o) => o.dueDate && daysUntil(o.dueDate, data.today) <= 7).length;
  const attention = [...data.agenda.overdue, ...data.agenda.today];
  const thisMonth = data.income.months.filter((m) => m.month === data.income.toMonth);
  const owed = data.insights.money.map((m) => ({ currency: m.currency, amount: m.awaitingPayment }));
  const received = thisMonth.map((m) => ({ currency: m.currency, amount: m.received }));
  // An empty money tile shows zero in the currency its neighbour shows, so "₪0" never sits next to "US$600".
  const currency = [...received, ...owed].find((r) => r.amount > 0)?.currency ?? mainCurrency(data.orders);

  return (
    <div className="space-y-6">
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 sm:gap-4">
        <Tile href="/projects" icon={Briefcase} tone="indigo" label="In progress" value={String(active.length)}
          note={dueSoon ? `${dueSoon} due within 7 days` : "No deadlines this week"} />
        <Tile href="/today" icon={AlertTriangle} tone={data.agenda.overdue.length ? "red" : "emerald"} label="Needs attention"
          value={String(attention.length)}
          note={data.agenda.overdue.length ? `${data.agenda.overdue.length} overdue` : "Nothing overdue"} />
        <Tile href="/projects" icon={Wallet} tone="amber" label="Awaiting payment"
          value={perCurrency(owed, currency)}
          note={`${data.agenda.awaitingPayment.length} order${data.agenda.awaitingPayment.length === 1 ? "" : "s"} delivered`} />
        <Tile href="/reports" icon={Banknote} tone="emerald" label="Received this month"
          value={perCurrency(received, currency)}
          note={`${thisMonth.reduce((n, m) => n + m.payments, 0)} payments`} />
      </div>

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        <section className={card}>
          <Heading title="Needs attention" href="/today" />
          {attention.length === 0
            ? <p className="px-5 pb-5 text-sm text-gray-400">All clear for today.</p>
            : <ul className="divide-y divide-gray-50">{attention.slice(0, 6).map((i, n) => <AttentionRow key={n} item={i} />)}</ul>}
        </section>

        <section className={card}>
          <Heading title="Active orders" href="/projects" />
          {active.length === 0
            ? <p className="px-5 pb-5 text-sm text-gray-400">No orders in progress.</p>
            : <ul className="divide-y divide-gray-50">{active.slice(0, 6).map((o) => <OrderRow key={o.id} order={o} today={data.today} />)}</ul>}
        </section>
      </div>
    </div>
  );
}

function daysUntil(date: string, today: number): number {
  return Math.ceil((new Date(date).getTime() - today) / 86_400_000);
}

const TONES = {
  indigo: "bg-indigo-50 text-indigo-600",
  red: "bg-red-50 text-red-600",
  amber: "bg-amber-50 text-amber-600",
  emerald: "bg-emerald-50 text-emerald-600",
} as const;

function Tile({ href, icon: Icon, tone, label, value, note }: {
  href: string; icon: React.ElementType; tone: keyof typeof TONES; label: string; value: string; note: string;
}) {
  return (
    <Link href={href} className={`${card} p-4 sm:p-5 hover:border-indigo-100 transition-colors min-w-0`}>
      <div className="flex items-start justify-between gap-2">
        <p className="text-xs font-medium text-gray-500">{label}</p>
        <span className={`p-1.5 rounded-lg ${TONES[tone]}`}><Icon className="w-4 h-4" /></span>
      </div>
      <p className="mt-2 text-lg sm:text-2xl font-semibold text-gray-900 truncate" title={value}>{value}</p>
      <p className={`mt-0.5 text-xs truncate ${tone === "red" ? "text-red-600" : "text-gray-400"}`}>{note}</p>
    </Link>
  );
}

function Heading({ title, href }: { title: string; href: string }) {
  return (
    <div className="flex items-center justify-between px-5 pt-5 pb-3">
      <h2 className="text-sm font-semibold text-gray-900">{title}</h2>
      <Link href={href} className="flex items-center text-xs text-indigo-600 hover:underline">All <ChevronRight className="w-3.5 h-3.5" /></Link>
    </div>
  );
}

function AttentionRow({ item }: { item: AgendaItem }) {
  const href = item.projectId ? `/projects/${item.projectId}` : item.vacancyId ? `/find-job?open=${item.vacancyId}` : "/tasks";
  return (
    <li>
      <Link href={href} className="flex items-start gap-3 px-5 py-3 hover:bg-gray-50">
        <CalendarClock className={`w-4 h-4 mt-0.5 shrink-0 ${item.isOverdue ? "text-red-500" : "text-gray-400"}`} />
        <div className="min-w-0">
          <p className="text-sm text-gray-900 truncate">{item.kind === "Task" ? `Task: ${item.title}` : item.title}</p>
          <p className="text-xs text-gray-400 truncate">
            {item.subtitle ? `${item.subtitle} · ` : ""}
            <span className={item.isOverdue ? "text-red-600" : ""}>
              {item.date ? formatDate(item.date) : "—"}{item.isOverdue ? " · overdue" : ""}
            </span>
          </p>
        </div>
      </Link>
    </li>
  );
}

function OrderRow({ order, today }: { order: ProjectSummary; today: number }) {
  const days = order.dueDate ? daysUntil(order.dueDate, today) : null;
  return (
    <li>
      <Link href={`/projects/${order.id}`} className="block px-5 py-3 hover:bg-gray-50">
        <div className="flex items-center justify-between gap-3">
          <p className="text-sm text-gray-900 truncate">{order.title}</p>
          {days !== null && (
            <span className={`shrink-0 text-xs ${days < 0 ? "text-red-600" : days <= 3 ? "text-amber-600" : "text-gray-400"}`}>
              {days < 0 ? `${-days} d late` : days === 0 ? "due today" : `${days} d left`}
            </span>
          )}
        </div>
        <div className="mt-1.5 flex items-center gap-3">
          <div className="flex-1 h-1.5 rounded-full bg-gray-100 overflow-hidden">
            <div className="h-full bg-indigo-500 rounded-full" style={{ width: `${order.progressPercent}%` }} />
          </div>
          <span className="text-[11px] text-gray-400 tabular-nums w-8 text-right">{order.progressPercent}%</span>
        </div>
        <p className={`mt-1 text-xs truncate ${order.nextAction ? "text-gray-500" : "text-amber-600"}`}>
          → {order.nextAction ?? "no next action"}
        </p>
      </Link>
    </li>
  );
}
