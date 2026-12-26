"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { AlertTriangle, ArrowDownRight, ArrowUpRight, Download, Loader2 } from "lucide-react";
import { locale, tr, useLang } from "@/lib/i18n";
import { reportsService } from "@/services/reports.service";
import { apiError } from "@/services/projects.service";
import { formatDate, formatHours, formatMoney } from "@/lib/utils";
import type { IncomeReport, MonthIncome } from "@/types";

const card = "bg-white rounded-2xl border border-gray-100 shadow-sm";
const BAR = "#6366f1"; // single series (validated vs white); text never wears it
const PERIODS = [6, 12, 24];

function monthLabel(key: string, style: "short" | "long" = "short") {
  const [y, m] = key.split("-").map(Number);
  const d = new Date(Date.UTC(y, m - 1, 1));
  return style === "short"
    ? d.toLocaleString(locale("en"), { month: "short", timeZone: "UTC" })
    : d.toLocaleString(locale("en"), { month: "long", year: "numeric", timeZone: "UTC" });
}

/** A clean axis maximum and 4 equal steps (0 / 1,000 / 2,000 …). */
function niceScale(max: number) {
  if (max <= 0) return { top: 4, ticks: [0, 1, 2, 3, 4] };
  const raw = max / 4;
  const mag = 10 ** Math.floor(Math.log10(raw));
  const step = [1, 2, 2.5, 5, 10].map((f) => f * mag).find((s) => s >= raw)!;
  return { top: step * 4, ticks: [0, 1, 2, 3, 4].map((i) => i * step) };
}

function compact(n: number) {
  return n >= 10000 ? new Intl.NumberFormat(locale("en"), { notation: "compact", maximumFractionDigits: 1 }).format(n) : n.toLocaleString(locale("en"));
}

function csvCell(v: string | number) {
  const s = String(v);
  return /[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
}

export function IncomeReportView() {
  useLang();
  const [months, setMonths] = useState(12);
  const [report, setReport] = useState<IncomeReport | null>(null);
  const [loadedFor, setLoadedFor] = useState<number | null>(null);
  const [error, setError] = useState("");
  const [picked, setPicked] = useState<string | null>(null);
  const [hover, setHover] = useState<number | null>(null);

  useEffect(() => {
    reportsService.income(months)
      .then((r) => { setReport(r); setError(""); })
      .catch((e) => setError(apiError(e, tr("Failed to load the report."))))
      .finally(() => setLoadedFor(months));
  }, [months]);

  const loading = loadedFor !== months;

  // Default currency: the one with the most money received in the window
  const currency = useMemo(() => {
    if (!report || report.currencies.length === 0) return null;
    if (picked && report.currencies.includes(picked)) return picked;
    const total = (c: string) => report.months.filter((m) => m.currency === c).reduce((s, m) => s + m.received, 0);
    return [...report.currencies].sort((a, b) => total(b) - total(a))[0];
  }, [report, picked]);

  const rows: MonthIncome[] = useMemo(
    () => (report && currency ? report.months.filter((m) => m.currency === currency) : []),
    [report, currency]);

  if (error) return <div className={`${card} p-6 text-sm text-red-600`}>{error}</div>;
  if (!report) {
    return <div className="flex justify-center py-16"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>;
  }

  if (!currency) {
    return (
      <div className={`${card} max-w-xl mx-auto p-8 text-center`}>
        <p className="text-sm font-medium text-gray-700">{tr("No payments yet")}</p>
        <p className="text-sm text-gray-500 mt-1">{tr("Record a payment on an order — income by month appears here.")}</p>
      </div>
    );
  }

  const current = rows[rows.length - 1];
  const previous = rows[rows.length - 2];
  const delta = previous && previous.received > 0 ? ((current.received - previous.received) / previous.received) * 100 : null;
  const rate = current.hours > 0 ? current.received / current.hours : null;
  const owed = report.outstanding.find((o) => o.currency === currency);
  const totalReceived = rows.reduce((s, m) => s + m.received, 0);
  const payments = report.payments.filter((p) => p.currency === currency);

  const { top, ticks } = niceScale(Math.max(...rows.map((m) => m.received)));
  const maxIndex = rows.reduce((best, m, i) => (m.received > rows[best].received ? i : best), 0);

  function exportCsv() {
    const header = [tr("Date"), tr("Order"), tr("Client"), tr("Currency"), tr("Amount"), tr("Type"), tr("Note")];
    const lines = payments.map((p) => [
      p.date.slice(0, 10), p.projectTitle, p.client ?? "", p.currency, p.amount,
      p.summary.startsWith("Prepayment") ? tr("Prepayment") : tr("Payment"), p.note ?? "",
    ].map(csvCell).join(","));
    const blob = new Blob(["﻿" + [header.join(","), ...lines].join("\n")], { type: "text/csv;charset=utf-8" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = tr("income-{currency}-{fromMonth}-to-{toMonth}.csv", { currency, fromMonth: report!.fromMonth, toMonth: report!.toMonth });
    a.click();
    URL.revokeObjectURL(a.href);
  }

  return (
    <div className="max-w-6xl mx-auto space-y-4 sm:space-y-6">
      {/* Filters: one row above the charts */}
      <div className="flex flex-wrap items-center gap-2">
        {report.currencies.length > 1 && (
          <div className="flex rounded-xl border border-gray-200 bg-white p-0.5" role="tablist" aria-label={tr("Currency")}>
            {report.currencies.map((c) => (
              <button key={c} role="tab" aria-selected={c === currency} onClick={() => setPicked(c)}
                className={`px-3 py-1.5 rounded-lg text-sm font-medium ${c === currency ? "bg-slate-900 text-white" : "text-gray-600 hover:bg-gray-50"}`}>
                {c}
              </button>
            ))}
          </div>
        )}
        <select value={months} onChange={(e) => setMonths(Number(e.target.value))} aria-label={tr("Period")}
          className="px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500">
          {PERIODS.map((p) => <option key={p} value={p}>{tr("Last {n} month|Last {n} months", { n: p })}</option>)}
        </select>
        {loading && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}
        <button onClick={exportCsv} disabled={payments.length === 0}
          className="ms-auto flex items-center gap-1.5 px-3 py-2 rounded-xl border border-gray-200 bg-white text-sm font-medium text-gray-600 hover:bg-gray-50 disabled:opacity-50">
          <Download className="w-4 h-4" /> {tr("Export CSV")}
        </button>
      </div>

      {/* Stat tiles */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 sm:gap-4">
        <Tile label={tr("Received in {month}", { month: monthLabel(current.month, "long") })} value={formatMoney(current.received, currency)}>
          {delta !== null ? (
            <span className={`inline-flex items-center gap-0.5 ${delta >= 0 ? "text-emerald-700" : "text-red-700"}`}>
              {delta >= 0 ? <ArrowUpRight className="rtl:-scale-x-100 w-3.5 h-3.5" /> : <ArrowDownRight className="w-3.5 h-3.5" />}
              {tr("{x}{delta}% vs {month}", { x: delta >= 0 ? "+" : "", delta: delta.toFixed(0), month: monthLabel(previous.month) })}
            </span>
          ) : previous ? <span>{tr("{received} in {month}", { received: formatMoney(previous.received, currency), month: monthLabel(previous.month) })}</span> : null}
        </Tile>
        <Tile label={tr("Hours this month")} value={formatHours(current.hours)}>
          {tr("on {currency} orders", { currency })}
        </Tile>
        <Tile label={tr("Received per hour")} value={rate !== null ? formatMoney(rate, currency) : "—"}>
          {rate !== null ? tr("this month's money ÷ this month's hours") : tr("no hours logged this month")}
        </Tile>
        <Tile label={tr("Awaiting payment")} value={formatMoney(owed?.awaitingPayment ?? 0, currency)}>
          {owed && owed.overdue > 0 ? (
            <span className="inline-flex items-center gap-1 text-red-700 font-medium">
              <AlertTriangle className="w-3.5 h-3.5" /> {tr("Overdue: {overdue} ({overdueOrders})", { overdue: formatMoney(owed.overdue, currency), overdueOrders: owed.overdueOrders })}
            </span>
          ) : <span>{owed ? tr("{n} delivered order|{n} delivered orders", { n: owed.awaitingOrders }) : tr("nothing delivered unpaid")}</span>}
        </Tile>
      </div>

      {/* Column chart: money received per month */}
      <section className={`${card} p-4 sm:p-6`}>
        <div className="flex flex-wrap items-baseline justify-between gap-2 mb-4">
          <div>
            <h2 className="text-sm font-semibold text-gray-900">{tr("Money received per month, {currency}", { currency })}</h2>
            <p className="text-xs text-gray-500 mt-0.5">{tr("{fromMonth} – {toMonth} · total {totalReceived}", { fromMonth: monthLabel(report.fromMonth, "long"), toMonth: monthLabel(report.toMonth, "long"), totalReceived: formatMoney(totalReceived, currency) })}</p>
          </div>
        </div>

        <div className="flex gap-2">
          {/* Y axis */}
          <div className="relative h-48 w-12 shrink-0 text-[11px] text-gray-500 tabular-nums">
            {ticks.map((t) => (
              <span key={t} className="absolute end-0" style={{ bottom: `${(t / top) * 100}%`, transform: "translateY(50%)" }}>
                {compact(t)}
              </span>
            ))}
          </div>
          <div className="flex-1 min-w-0">
            <div className="relative h-48">
              {ticks.map((t) => (
                <div key={t} className="absolute inset-x-0 h-px bg-gray-100" style={{ bottom: `${(t / top) * 100}%` }} />
              ))}
              <div className="absolute inset-0 flex">
                {rows.map((m, i) => {
                  const h = (m.received / top) * 100;
                  const showLabel = m.received > 0 && (i === rows.length - 1 || i === maxIndex);
                  return (
                    <div key={m.month} className="relative flex-1 flex items-end justify-center cursor-default"
                      onMouseEnter={() => setHover(i)} onMouseLeave={() => setHover(null)}
                      onFocus={() => setHover(i)} onBlur={() => setHover(null)} tabIndex={0}
                      aria-label={`${monthLabel(m.month, "long")}: ${formatMoney(m.received, currency)}`}>
                      {hover === i && <div className="absolute inset-y-0 inset-x-0.5 bg-gray-50 rounded" aria-hidden />}
                      {showLabel && (
                        <span className="absolute text-[11px] font-medium text-gray-700 tabular-nums whitespace-nowrap"
                          style={{ bottom: `calc(${h}% + 4px)` }}>{compact(Math.round(m.received))}</span>
                      )}
                      <div className="relative w-[60%] max-w-6 rounded-t" style={{ height: `${h}%`, background: BAR, minHeight: m.received > 0 ? 2 : 0 }} />
                      {hover === i && (
                        <div style={{ bottom: `min(calc(${h}% + 22px), calc(100% - 100px))` }}
                          className={`absolute z-10 w-44 rounded-lg bg-slate-900 text-white text-xs p-2.5 shadow-lg pointer-events-none ${
                          i < 2 ? "start-0" : i > rows.length - 3 ? "end-0" : "left-1/2 -translate-x-1/2"
                        }`}>
                          <p className="font-semibold mb-1">{monthLabel(m.month, "long")}</p>
                          <p className="flex justify-between"><span className="text-slate-300">{tr("Received")}</span>{formatMoney(m.received, currency)}</p>
                          <p className="flex justify-between"><span className="text-slate-300">{tr("Payments")}</span>{m.payments}</p>
                          <p className="flex justify-between"><span className="text-slate-300">{tr("Hours")}</span>{formatHours(m.hours)}</p>
                          <p className="flex justify-between"><span className="text-slate-300">{tr("Orders paid")}</span>{m.ordersPaid}</p>
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
            {/* X axis */}
            <div className="flex mt-1.5 border-t border-gray-200 pt-1.5">
              {rows.map((m, i) => (
                <span key={m.month} className={`flex-1 text-center text-[11px] text-gray-500 ${
                  rows.length > 6 && (rows.length - 1 - i) % 2 === 1 ? "invisible sm:visible" : ""}`}>
                  {monthLabel(m.month)}
                </span>
              ))}
            </div>
          </div>
        </div>
      </section>

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4 sm:gap-6">
        {/* Table view of the chart */}
        <section className={`${card} overflow-hidden`}>
          <h2 className="px-4 sm:px-6 py-4 text-sm font-semibold text-gray-900 border-b border-gray-100">{tr("By month")}</h2>
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="text-start text-xs text-gray-500">
                  <th className="px-4 sm:px-6 py-2 font-medium">{tr("Month")}</th>
                  <th className="px-2 py-2 font-medium text-end">{tr("Received")}</th>
                  <th className="px-2 py-2 font-medium text-end">{tr("Hours")}</th>
                  <th className="px-4 sm:px-6 py-2 font-medium text-end">{tr("Per hour")}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-50">
                {[...rows].reverse().map((m) => (
                  <tr key={m.month}>
                    <td className="px-4 sm:px-6 py-2 text-gray-700 whitespace-nowrap">{monthLabel(m.month, "long")}</td>
                    <td className="px-2 py-2 text-end tabular-nums text-gray-900 font-medium">{m.received ? formatMoney(m.received, currency) : "—"}</td>
                    <td className="px-2 py-2 text-end tabular-nums text-gray-600">{m.hours ? formatHours(m.hours) : "—"}</td>
                    <td className="px-4 sm:px-6 py-2 text-end tabular-nums text-gray-600">
                      {m.hours > 0 && m.received > 0 ? formatMoney(m.received / m.hours, currency) : "—"}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>

        {/* Payments */}
        <section className={`${card} overflow-hidden`}>
          <h2 className="px-4 sm:px-6 py-4 text-sm font-semibold text-gray-900 border-b border-gray-100">
            {tr("Payments")} <span className="font-normal text-gray-400">({payments.length})</span>
          </h2>
          {payments.length === 0 && <p className="px-6 py-8 text-center text-sm text-gray-400">{tr("No payments in this period.")}</p>}
          <ul className="divide-y divide-gray-50 max-h-[26rem] overflow-y-auto">
            {payments.map((p, i) => (
              <li key={`${p.projectId}-${p.date}-${i}`} className="flex items-start justify-between gap-3 px-4 sm:px-6 py-2.5">
                <div className="min-w-0">
                  <Link href={`/projects/${p.projectId}`} className="text-sm text-gray-900 hover:text-indigo-600 hover:underline line-clamp-1">{p.projectTitle}</Link>
                  <p className="text-[11px] text-gray-500">
                    {formatDate(p.date)}{p.client ? ` · ${p.client}` : ""}{p.summary.startsWith("Prepayment") ? ` · ${tr("prepayment")}` : ""}{p.note ? ` · ${p.note}` : ""}
                  </p>
                </div>
                <span className="text-sm font-semibold text-gray-900 tabular-nums whitespace-nowrap">{formatMoney(p.amount, p.currency)}</span>
              </li>
            ))}
          </ul>
        </section>
      </div>

      <p className="text-xs text-gray-400">
        {tr("Months are calendar months (UTC). Money is counted when it was received; currencies are never added together.")}
      </p>
    </div>
  );
}

function Tile({ label, value, children }: { label: string; value: string; children?: React.ReactNode }) {
  return (
    <div className={`${card} p-4`}>
      <p className="text-xs text-gray-500">{label}</p>
      <p className="text-xl sm:text-2xl font-semibold text-gray-900 mt-1 tabular-nums">{value}</p>
      {children && <p className="text-xs text-gray-500 mt-1">{children}</p>}
    </div>
  );
}
