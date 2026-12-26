"use client";

import { useEffect, useState } from "react";
import { AlertTriangle, Loader2, MapPinned, Save } from "lucide-react";
import { locale, tr, trNodes, useLang } from "@/lib/i18n";
import { placesService, type PlacesStatus } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";

const input = "w-full px-3 py-2 rounded-lg border border-gray-200 text-sm focus:outline-none focus:ring-2 focus:ring-indigo-200";
const label = "block text-xs font-medium text-gray-600 mb-1";

interface Form { daily: string; monthly: string; trialEndsOn: string }

const toForm = (s: PlacesStatus): Form => ({
  daily: String(s.dailyLimit),
  monthly: String(s.monthlyLimit),
  trialEndsOn: s.trialEndsOn ?? "",
});

const n = (v: number) => v.toLocaleString(locale("en-US"));
const usd = (v: number) => `$${v.toFixed(2)}`;

function monthName(ym: string) {
  const [y, m] = ym.split("-").map(Number);
  return new Date(Date.UTC(y, m - 1, 1)).toLocaleString(locale("en-US"), { month: "short", year: "numeric", timeZone: "UTC" });
}

function Meter({ title, used, limit, note }: { title: string; used: number; limit: number; note: string }) {
  useLang();
  const pct = limit > 0 ? Math.min(100, Math.round((used / limit) * 100)) : 100;
  const color = pct >= 100 ? "bg-red-500" : pct >= 80 ? "bg-amber-500" : "bg-indigo-500";
  return (
    <div>
      <div className="flex items-baseline justify-between text-sm">
        <span className="font-medium text-gray-700">{title}</span>
        <span className="text-gray-900 tabular-nums">{trNodes("{used} of {limit}", { used: <b>{n(used)}</b>, limit: n(limit) })}</span>
      </div>
      <div className="mt-1.5 h-2 rounded-full bg-gray-100 overflow-hidden">
        <div className={`h-full rounded-full ${color}`} style={{ width: `${pct}%` }} />
      </div>
      <p className="mt-1 text-xs text-gray-400">{note}</p>
    </div>
  );
}

/** How many Google search requests were used, against the CRM's limits and Google's free allowance; the limits; reminders. */
export function GoogleUsageCard() {
  useLang();
  const [status, setStatus] = useState<PlacesStatus | null>(null);
  const [form, setForm] = useState<Form | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");

  useEffect(() => {
    placesService.status()
      .then((s) => { setStatus(s); setForm(toForm(s)); })
      .catch((e) => setError(apiError(e, tr("Failed to load the Google search usage."))));
  }, []);

  async function save(e: React.FormEvent) {
    e.preventDefault();
    if (!form) return;
    setBusy(true);
    setError("");
    setMessage("");
    try {
      const s = await placesService.saveSettings({
        dailyLimit: Number(form.daily),
        monthlyLimit: Number(form.monthly),
        trialEndsOn: form.trialEndsOn || null,
      });
      setStatus(s);
      setForm(toForm(s));
      setMessage(tr("Saved."));
    } catch (err) {
      setError(apiError(err, tr("Failed to save the limits.")));
    } finally {
      setBusy(false);
    }
  }

  const peak = status ? Math.max(1, ...status.history.map((h) => h.requests)) : 1;

  return (
    <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-6 space-y-5">
      <div className="flex items-start justify-between gap-3">
        <div>
          <h2 className="text-sm font-semibold text-gray-900 flex items-center gap-2">
            <MapPinned className="w-4 h-4 text-indigo-600" /> {tr("Google search usage")}
          </h2>
          <p className="text-xs text-gray-500 mt-1">{tr("Every search or “More” on “Find on Google” is one paid-tier request. The CRM stops by itself at your limits.")}</p>
        </div>
        {status && (
          <span className={`shrink-0 text-xs font-medium px-2 py-0.5 rounded-full ${status.configured ? "bg-green-50 text-green-700" : "bg-gray-100 text-gray-500"}`}>
            {status.configured ? tr("On") : tr("No key on the server")}
          </span>
        )}
      </div>

      {!status && !error && <Loader2 className="w-5 h-5 animate-spin text-gray-400" />}

      {status && (
        <>
          {status.warnings.length > 0 && (
            <div className="space-y-2">
              {status.warnings.map((w) => (
                <p key={w} className="flex gap-2 text-sm text-amber-900 bg-amber-50 border border-amber-100 rounded-xl px-3 py-2">
                  <AlertTriangle className="w-4 h-4 mt-0.5 shrink-0" /> {w}
                </p>
              ))}
            </div>
          )}

          <div className="grid gap-4 sm:grid-cols-2">
            <Meter title={tr("Today")} used={status.today} limit={status.dailyLimit} note={tr("Resets at midnight (UTC).")} />
            <Meter title={tr("This month")} used={status.month} limit={status.monthlyLimit} note={tr("Resets on the 1st (UTC).")} />
          </div>

          <div className="grid gap-3 sm:grid-cols-3 text-sm">
            <div className="rounded-xl bg-gray-50 border border-gray-100 p-3">
              <p className="text-xs text-gray-500">{tr("Free from Google each month")}</p>
              <p className="font-semibold text-gray-900">{tr("{freePerMonth} requests", { freePerMonth: n(status.freePerMonth) })}</p>
            </div>
            <div className="rounded-xl bg-gray-50 border border-gray-100 p-3">
              <p className="text-xs text-gray-500">{tr("Free left this month")}</p>
              <p className="font-semibold text-gray-900">{n(Math.max(0, status.freePerMonth - status.month))}</p>
            </div>
            <div className={`rounded-xl border p-3 ${status.estimatedCostUsd > 0 ? "bg-red-50 border-red-100" : "bg-gray-50 border-gray-100"}`}>
              <p className="text-xs text-gray-500">{tr("Estimated cost this month")}</p>
              <p className={`font-semibold ${status.estimatedCostUsd > 0 ? "text-red-700" : "text-gray-900"}`}>{usd(status.estimatedCostUsd)}</p>
            </div>
          </div>
          <p className="text-xs text-gray-400 -mt-2">
            {tr("Above the free {freePerMonth}, Google charges about {pricePer1000Usd} per 1,000 requests. An estimate from the CRM’s own count — Google’s bill is the final word.", { freePerMonth: n(status.freePerMonth), pricePer1000Usd: usd(status.pricePer1000Usd) })}
          </p>

          <div>
            <p className="text-xs font-medium text-gray-600 mb-2">{tr("Last 6 months")}</p>
            <ul className="space-y-1.5">
              {status.history.map((h) => (
                <li key={h.month} className="flex items-center gap-3 text-xs">
                  <span className="w-20 text-gray-500">{monthName(h.month)}</span>
                  <span className="flex-1 h-1.5 rounded-full bg-gray-100 overflow-hidden">
                    <span className="block h-full bg-indigo-300 rounded-full" style={{ width: `${Math.round((h.requests / peak) * 100)}%` }} />
                  </span>
                  <span className="w-14 text-end tabular-nums text-gray-700">{n(h.requests)}</span>
                </li>
              ))}
            </ul>
          </div>

          {form && (
            <form onSubmit={save} className="border-t border-gray-100 pt-4 space-y-3">
              <div className="grid gap-3 sm:grid-cols-3">
                <div>
                  <label className={label} htmlFor="places-daily">{tr("Daily limit")}</label>
                  <input id="places-daily" type="number" min={0} max={Number(form.monthly) || 0} className={input}
                    value={form.daily} onChange={(e) => setForm({ ...form, daily: e.target.value })} required />
                </div>
                <div>
                  <label className={label} htmlFor="places-monthly">{tr("Monthly limit (max {freePerMonth})", { freePerMonth: n(status.freePerMonth) })}</label>
                  <input id="places-monthly" type="number" min={0} max={status.freePerMonth} className={input}
                    value={form.monthly} onChange={(e) => setForm({ ...form, monthly: e.target.value })} required />
                </div>
                <div>
                  <label className={label} htmlFor="places-trial">{tr("Google Free Trial ends on")}</label>
                  <input id="places-trial" type="date" className={input}
                    value={form.trialEndsOn} onChange={(e) => setForm({ ...form, trialEndsOn: e.target.value })} />
                </div>
              </div>
              <p className="text-xs text-gray-400">
                {tr("Reminders (here and in the Telegram morning digest): at 80% of the monthly limit, and from 14 days before the Free Trial ends.")}
              </p>
              <div className="flex items-center gap-3">
                <button type="submit" disabled={busy}
                  className="inline-flex items-center gap-1.5 px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
                  {busy ? <Loader2 className="w-4 h-4 animate-spin" /> : <Save className="w-4 h-4" />} {tr("Save")}
                </button>
                {message && <span className="text-sm text-green-700">{message}</span>}
              </div>
            </form>
          )}
        </>
      )}

      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}
    </div>
  );
}
