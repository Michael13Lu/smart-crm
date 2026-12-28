"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Link from "next/link";
import { Bell, Check, MessagesSquare } from "lucide-react";
import { useReplies } from "@/components/layout/replies-context";
import { tr, useLang } from "@/lib/i18n";
import { remindersService } from "@/services/projects.service";
import { formatDate } from "@/lib/utils";
import { REMINDER_LABELS } from "@/features/projects/constants";
import type { Reminder } from "@/types";

const POLL_MS = 60_000;

/** Reminders that are due now and new replies in the discussions (inside the site only). */
export function NotificationsBell() {
  useLang();
  const [items, setItems] = useState<Reminder[]>([]);
  const replies = useReplies();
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

  const count = items.length + replies.count;

  return (
    <div className="relative" ref={ref}>
      <button onClick={() => { setOpen((o) => !o); if (!open) { load(); replies.refresh(); } }}
        aria-label={count ? tr("Notifications: {count}", { count }) : tr("Notifications")}
        className="relative p-2 rounded-lg text-gray-500 hover:bg-gray-100 transition-colors">
        <Bell className="w-5 h-5" />
        {count > 0 && (
          <span className="absolute top-0.5 end-0.5 min-w-4 h-4 px-1 rounded-full bg-red-500 text-white text-[10px] font-semibold leading-4 text-center">
            {count > 9 ? "9+" : count}
          </span>
        )}
      </button>

      {open && (
        <div className="fixed inset-x-3 top-16 sm:absolute sm:inset-x-auto sm:end-0 sm:top-full sm:mt-2 sm:w-88 bg-white rounded-2xl border border-gray-100 shadow-xl z-50 max-h-[75vh] overflow-y-auto">
          {(replies.topics.length > 0 || replies.failed) && <section className="border-b border-gray-100">
            <div className="flex items-center justify-between px-4 py-3">
              <p className="text-sm font-semibold text-gray-900">{tr("New replies")}</p>
              <Link href="/discussions" onClick={() => setOpen(false)} className="text-xs text-indigo-600 hover:underline">{tr("All discussions")}</Link>
            </div>
            {replies.failed && <p className="px-4 pb-3 text-xs text-red-600">{tr("Could not load the discussions.")}</p>}
            <ul className="divide-y divide-gray-50">
              {replies.topics.map((t) => (
                <li key={t.id}>
                  <Link href={`/discussions?topic=${t.id}&message=${t.messageId}`} onClick={() => setOpen(false)} className="flex items-start gap-2.5 px-4 py-3 hover:bg-gray-50">
                    <MessagesSquare className="mt-0.5 h-4 w-4 shrink-0 text-indigo-500" />
                    <span className="min-w-0 flex-1">
                      <span className="flex items-center gap-2">
                        <b className="min-w-0 flex-1 truncate text-sm font-medium text-gray-900" dir="auto">{t.author}</b>
                        {t.count > 1 && <span className="shrink-0 rounded-full bg-indigo-600 px-2 py-0.5 text-[11px] font-medium text-white">{tr("{new} new", { new: t.count })}</span>}
                      </span>
                      <span className="block truncate text-xs text-gray-700" dir="auto">{t.title}</span>
                      <span className="mt-0.5 line-clamp-2 break-words text-xs text-gray-500" dir="auto">{t.text}</span>
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          </section>}
          <div className="flex items-center justify-between px-4 py-3 border-b border-gray-100">
            <p className="text-sm font-semibold text-gray-900">{tr("Reminders")}</p>
            <Link href="/today" onClick={() => setOpen(false)} className="text-xs text-indigo-600 hover:underline">{tr("Open Today")}</Link>
          </div>
          {failed && <p className="px-4 py-3 text-xs text-red-600">{tr("Could not load reminders.")}</p>}
          {!failed && items.length === 0 && <p className="px-4 py-6 text-center text-sm text-gray-400">{tr("Nothing due right now.")}</p>}
          <ul className="divide-y divide-gray-50">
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
