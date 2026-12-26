"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Link from "next/link";
import { Bell, Check } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { remindersService } from "@/services/projects.service";
import { formatDate } from "@/lib/utils";
import { REMINDER_LABELS } from "@/features/projects/constants";
import type { Reminder } from "@/types";

const POLL_MS = 60_000;

/** In-app reminders that are due now (no external channel). */
export function NotificationsBell() {
  useLang();
  const [items, setItems] = useState<Reminder[]>([]);
  const [open, setOpen] = useState(false);
  const [failed, setFailed] = useState(false);
  const ref = useRef<HTMLDivElement>(null);

  const load = useCallback(() => {
    remindersService.getDue()
      .then((r) => { setItems(r); setFailed(false); })
      .catch(() => setFailed(true));
  }, []);

  useEffect(() => {
    const first = setTimeout(load, 0);
    const timer = setInterval(load, POLL_MS);
    return () => { clearTimeout(first); clearInterval(timer); };
  }, [load]);

  useEffect(() => {
    if (!open) return;
    function onDown(e: MouseEvent) {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false);
    }
    function onKey(e: KeyboardEvent) { if (e.key === "Escape") setOpen(false); }
    document.addEventListener("mousedown", onDown);
    document.addEventListener("keydown", onKey);
    return () => { document.removeEventListener("mousedown", onDown); document.removeEventListener("keydown", onKey); };
  }, [open]);

  async function markRead(id: string) {
    setItems((list) => list.filter((r) => r.id !== id));
    try { await remindersService.markRead(id); } catch { load(); }
  }

  const count = items.length;

  return (
    <div className="relative" ref={ref}>
      <button onClick={() => { setOpen((o) => !o); if (!open) load(); }}
        aria-label={count ? tr("{count} reminders", { count }) : tr("Reminders")}
        className="relative p-2 rounded-lg text-gray-500 hover:bg-gray-100 transition-colors">
        <Bell className="w-5 h-5" />
        {count > 0 && (
          <span className="absolute top-0.5 end-0.5 min-w-4 h-4 px-1 rounded-full bg-red-500 text-white text-[10px] font-semibold leading-4 text-center">
            {count > 9 ? "9+" : count}
          </span>
        )}
      </button>

      {open && (
        <div className="absolute end-0 mt-2 w-[min(22rem,calc(100vw-1.5rem))] bg-white rounded-2xl border border-gray-100 shadow-xl z-50 overflow-hidden">
          <div className="flex items-center justify-between px-4 py-3 border-b border-gray-100">
            <p className="text-sm font-semibold text-gray-900">{tr("Reminders")}</p>
            <Link href="/today" onClick={() => setOpen(false)} className="text-xs text-indigo-600 hover:underline">{tr("Open Today")}</Link>
          </div>
          {failed && <p className="px-4 py-3 text-xs text-red-600">{tr("Could not load reminders.")}</p>}
          {!failed && count === 0 && <p className="px-4 py-6 text-center text-sm text-gray-400">{tr("Nothing due right now.")}</p>}
          <ul className="max-h-80 overflow-y-auto divide-y divide-gray-50">
            {items.map((r) => (
              <li key={r.id} className="flex items-start gap-2 px-4 py-3">
                <span className={`w-2 h-2 rounded-full mt-1.5 shrink-0 ${r.isOverdue ? "bg-red-500" : "bg-amber-400"}`} />
                <Link href={`/projects/${r.projectId}`} onClick={() => setOpen(false)} className="flex-1 min-w-0">
                  <p className="text-sm font-medium text-gray-900">{tr(REMINDER_LABELS[r.kind])}</p>
                  <p className="text-xs text-gray-500 truncate">{r.projectTitle}</p>
                  <p className={`text-[11px] ${r.isOverdue ? "text-red-600" : "text-gray-400"}`}>
                    {r.isOverdue ? `${tr("overdue ·")} ` : ""}{formatDate(r.dueAt)}
                  </p>
                </Link>
                <button onClick={() => markRead(r.id)} title={tr("Mark as read")}
                  className="p-1 rounded-lg text-gray-300 hover:text-emerald-600 hover:bg-emerald-50"><Check className="w-4 h-4" /></button>
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  );
}
