"use client";

import { useState } from "react";
import Link from "next/link";
import { Loader2, Play, Square, Timer } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { apiError } from "@/services/projects.service";
import { useElapsed, useTimer } from "@/components/layout/timer-context";

/** Asks what was done, then stops the timer (logs the time) or discards it. */
function StopPanel({ onClose, align = "right" }: { onClose: (message?: string) => void; align?: "left" | "right" }) {
  useLang();
  const { stop, cancel } = useTimer();
  const [summary, setSummary] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function act(action: () => Promise<string | undefined>) {
    setBusy(true);
    setError("");
    try {
      onClose(await action());
    } catch (e) {
      setError(apiError(e, tr("Failed to stop the timer.")));
      setBusy(false);
    }
  }

  return (
    <div className={`absolute top-full mt-2 z-50 w-72 max-w-[calc(100vw-1.5rem)] bg-white rounded-xl border border-gray-200 shadow-lg p-3 space-y-2 ${
      align === "right" ? "end-0" : "start-0"
    }`}>
      <textarea autoFocus rows={2} value={summary} onChange={(e) => setSummary(e.target.value)}
        placeholder={tr("What did you do? (optional)")}
        className="w-full px-3 py-2 rounded-lg border border-gray-200 text-sm text-gray-700 resize-none focus:outline-none focus:ring-2 focus:ring-indigo-500" />
      {error && <p className="text-xs text-red-600">{error}</p>}
      <div className="flex items-center justify-between gap-2">
        <button disabled={busy}
          onClick={() => confirm(tr("Discard this time? Nothing will be logged.")) && act(async () => { await cancel(); return tr("Timer discarded"); })}
          className="text-xs text-gray-500 hover:text-red-600 disabled:opacity-50">{tr("Discard")}</button>
        <div className="flex gap-2">
          <button onClick={() => onClose()} disabled={busy}
            className="px-2.5 py-1.5 rounded-lg text-xs text-gray-600 border border-gray-200">{tr("Keep running")}</button>
          <button disabled={busy}
            onClick={() => act(async () => {
              const r = await stop(summary.trim());
              return r.logged ? tr("Logged {hours} h", { hours: r.hours }) : tr("Under a minute — not logged");
            })}
            className="flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-indigo-600 text-white text-xs font-medium disabled:opacity-60">
            {busy && <Loader2 className="w-3 h-3 animate-spin" />} {tr("Save time")}
          </button>
        </div>
      </div>
    </div>
  );
}

/** Running timer in the page header: visible on every page, links to its order. */
export function HeaderTimer() {
  useLang();
  const { timer } = useTimer();
  const elapsed = useElapsed(timer?.startedAt);
  const [stopping, setStopping] = useState(false);
  const [note, setNote] = useState("");

  if (!timer) {
    return note ? <span className="hidden sm:inline text-xs text-emerald-600">{note}</span> : null;
  }

  return (
    <div className="relative flex items-center gap-1 ps-2.5 pe-1 py-1 rounded-lg bg-indigo-50 text-indigo-700">
      <span className="w-2 h-2 rounded-full bg-red-500 animate-pulse shrink-0" aria-hidden />
      <Link href={`/projects/${timer.projectId}`} title={timer.projectTitle}
        className="flex items-center gap-1.5 text-xs font-medium min-w-0 hover:underline">
        <span className="tabular-nums">{elapsed}</span>
        <span className="hidden lg:inline max-w-40 truncate text-indigo-500">{timer.projectTitle}</span>
      </Link>
      <button onClick={() => setStopping((v) => !v)} title={tr("Stop timer")} aria-label={tr("Stop timer")}
        className="p-1 rounded-md hover:bg-indigo-100"><Square className="w-3.5 h-3.5 fill-current" /></button>
      {stopping && (
        <StopPanel onClose={(message) => {
          setStopping(false);
          if (message) { setNote(message); setTimeout(() => setNote(""), 4000); }
        }} />
      )}
    </div>
  );
}

/** Start / stop button on an order card. */
export function ProjectTimerButton({ projectId }: { projectId: string }) {
  useLang();
  const { timer, start } = useTimer();
  const running = timer?.projectId === projectId;
  const elapsed = useElapsed(running ? timer?.startedAt : undefined);
  const [stopping, setStopping] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState("");

  async function onStart() {
    if (timer && !confirm(tr("The timer is running on \"{projectTitle}\". Stop it, log that time and start here?", { projectTitle: timer.projectTitle }))) return;
    setBusy(true);
    setMessage("");
    try {
      await start(projectId);
    } catch (e) {
      setMessage(apiError(e, tr("Failed to start the timer.")));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="relative flex items-center gap-2">
      {running ? (
        <button onClick={() => setStopping((v) => !v)}
          className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium">
          <Square className="w-3.5 h-3.5 fill-current" />
          <span className="tabular-nums">{elapsed}</span>
        </button>
      ) : (
        <button onClick={onStart} disabled={busy} title={tr("Start the work timer")}
          className="flex items-center gap-1.5 px-3 py-2 rounded-xl border border-gray-200 text-sm font-medium text-gray-600 hover:bg-gray-50 disabled:opacity-60">
          {busy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Play className="w-3.5 h-3.5" />}
          <span className="hidden sm:inline">{tr("Timer")}</span>
        </button>
      )}
      {message && <span className="text-xs text-gray-500 flex items-center gap-1"><Timer className="w-3 h-3" />{message}</span>}
      {stopping && (
        <StopPanel align="left" onClose={(m) => {
          setStopping(false);
          if (m) { setMessage(m); setTimeout(() => setMessage(""), 4000); }
        }} />
      )}
    </div>
  );
}
