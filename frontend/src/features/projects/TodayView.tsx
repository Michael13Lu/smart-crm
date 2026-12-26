"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { AlertTriangle, CalendarCheck, Clock, Hourglass, RefreshCw, Wallet } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { apiError, projectsService } from "@/services/projects.service";
import { formatDate, formatMoney } from "@/lib/utils";
import { NA } from "./constants";
import { card } from "./ui";
import type { Agenda, AgendaItem, ProjectSummary } from "@/types";

/** "What to do now": overdue, due today, waiting for a client reply, waiting for payment. */
export function TodayView() {
  useLang();
  const [agenda, setAgenda] = useState<Agenda | null>(null);
  const [error, setError] = useState("");

  const load = useCallback(() => {
    setError("");
    projectsService.getAgenda().then(setAgenda).catch((e) => setError(apiError(e, tr("Failed to load today's agenda."))));
  }, []);

  useEffect(() => {
    const t = setTimeout(load, 0);
    return () => clearTimeout(t);
  }, [load]);

  if (error) {
    return (
      <div className="max-w-5xl mx-auto text-sm text-red-700 bg-red-50 border border-red-100 px-4 py-3 rounded-xl flex items-center justify-between">
        {error}
        <button onClick={load} className="flex items-center gap-1 text-xs font-medium"><RefreshCw className="w-3.5 h-3.5" /> {tr("Retry")}</button>
      </div>
    );
  }
  if (!agenda) {
    return <div className="max-w-5xl mx-auto grid md:grid-cols-2 gap-4 animate-pulse">{[0, 1, 2, 3].map((i) => <div key={i} className="h-40 bg-gray-100 rounded-2xl" />)}</div>;
  }

  const empty = !agenda.overdue.length && !agenda.today.length && !agenda.awaitingReply.length && !agenda.awaitingPayment.length;

  return (
    <div className="max-w-5xl mx-auto space-y-4">
      {empty && (
        <div className={`${card} p-8 text-center`}>
          <CalendarCheck className="w-8 h-8 text-emerald-500 mx-auto" />
          <p className="text-sm text-gray-600 mt-2">{tr("Nothing overdue or due today.")}</p>
          <Link href="/projects" className="text-sm text-indigo-600 hover:underline mt-1 inline-block">{tr("Go to orders")}</Link>
        </div>
      )}
      {!empty && <div className="grid md:grid-cols-2 gap-4">
        <Panel title={tr("Overdue")} icon={AlertTriangle} tone="text-red-600" count={agenda.overdue.length}>
          {agenda.overdue.map((i, n) => <Item key={n} item={i} />)}
        </Panel>
        <Panel title={tr("Due today")} icon={Clock} tone="text-amber-600" count={agenda.today.length}>
          {agenda.today.map((i, n) => <Item key={n} item={i} />)}
        </Panel>
        <Panel title={tr("Awaiting client reply")} icon={Hourglass} tone="text-sky-600" count={agenda.awaitingReply.length}>
          {agenda.awaitingReply.map((p) => <ProjectRow key={p.id} p={p} />)}
        </Panel>
        <Panel title={tr("Awaiting payment")} icon={Wallet} tone="text-violet-600" count={agenda.awaitingPayment.length}>
          {agenda.awaitingPayment.map((p) => <ProjectRow key={p.id} p={p} money />)}
        </Panel>
      </div>}
    </div>
  );
}

function Panel({ title, icon: Icon, tone, count, children }: {
  title: string; icon: typeof Clock; tone: string; count: number; children: React.ReactNode;
}) {
  useLang();
  return (
    <section className={card}>
      <h2 className="flex items-center gap-2 px-4 py-3 border-b border-gray-100 text-sm font-semibold text-gray-900">
        <Icon className={`w-4 h-4 ${tone}`} /> {title}
        <span className="ms-auto text-xs font-medium text-gray-400">{count}</span>
      </h2>
      {count === 0 ? <p className="px-4 py-5 text-sm text-gray-400 text-center">{tr("Nothing here.")}</p> : <ul className="divide-y divide-gray-50">{children}</ul>}
    </section>
  );
}

function Item({ item }: { item: AgendaItem }) {
  useLang();
  const href = item.projectId ? `/projects/${item.projectId}` : item.vacancyId ? `/find-job?open=${item.vacancyId}` : "/tasks";
  return (
    <li>
      <Link href={href} className="block px-4 py-3 hover:bg-gray-50">
        <p className="text-sm font-medium text-gray-900">{item.kind === "Task" ? tr("Task: {title}", { title: item.title }) : trServer(item.title)}</p>
        {item.subtitle && <p className="text-xs text-gray-500 truncate">{item.kind === "Task" ? trServer(item.subtitle) : item.subtitle}</p>}
        <p className={`text-[11px] mt-0.5 ${item.isOverdue ? "text-red-600" : "text-gray-400"}`}>
          {item.date ? formatDate(item.date) : tr(NA)}{item.isOverdue ? ` · ${tr("overdue")}` : ""}
        </p>
      </Link>
    </li>
  );
}

function ProjectRow({ p, money }: { p: ProjectSummary; money?: boolean }) {
  useLang();
  const remaining = p.agreedPrice != null ? p.agreedPrice - (p.paidAmount ?? 0) : null;
  return (
    <li>
      <Link href={`/projects/${p.id}`} className="block px-4 py-3 hover:bg-gray-50">
        <p className="text-sm font-medium text-gray-900 truncate">{p.title}</p>
        <p className="text-xs text-gray-500 truncate">
          {p.lead?.name ?? tr("Client {na}", { na: tr(NA) })}
          {money && ` · ${tr("due {x}", { x: remaining != null ? formatMoney(remaining, p.currency) : tr(NA) })}`}
        </p>
        {p.nearestDate && (
          <p className="text-[11px] text-gray-400 mt-0.5">{trServer(p.nearestDate.label)}: {formatDate(p.nearestDate.date)}</p>
        )}
      </Link>
    </li>
  );
}
