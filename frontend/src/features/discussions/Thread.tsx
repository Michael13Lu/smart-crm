"use client";

import { useEffect, useRef, useState } from "react";
import { ArrowLeft, Check, Loader2, Pencil, Trash2 } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { discussionsService, type DiscussionStatus, type DiscussionThread } from "@/services/discussions.service";
import { AskOpinion } from "./AskOpinion";
import { StatusBadge, when } from "./shared";

const STATUSES: { key: DiscussionStatus; label: string }[] = [
  { key: "Open", label: msg("Open: still talking") }, { key: "Decided", label: msg("Decided: to do") }, { key: "Done", label: msg("Done") }, { key: "Declined", label: msg("Declined") },
];
const field = "w-full rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-indigo-500";
const quiet = "inline-flex items-center gap-1 rounded-lg px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-100 disabled:opacity-60";

/** One conversation: the conclusion on top, the messages in order, and the user's answer. */
export function Thread({ thread, from, busy, run, onAnswered, onBack }: {
  thread: DiscussionThread; /** The message a notification led to. */ from: string | null; busy: boolean; run: (action: () => Promise<DiscussionThread | null>) => Promise<boolean>; onAnswered: (thread: DiscussionThread) => void; onBack: () => void;
}) {
  useLang();
  const { discussion: d, messages } = thread;
  const [reply, setReply] = useState("");
  const [edit, setEdit] = useState<{ status: DiscussionStatus; summary: string } | null>(null);
  // The first message of an assistant that was not read when the topic was opened
  const firstNew = d.new > 0 ? messages.filter((m) => !m.byUser).at(-d.new)?.id : undefined;
  const target = messages.some((m) => m.id === from) ? from : firstNew;
  const targetRef = useRef<HTMLLIElement>(null);
  useEffect(() => { if (target) targetRef.current?.scrollIntoView({ block: "start" }); }, [target]);
  const waits = !d.confirmed && !!d.summary;

  return (
    <article className="min-w-0 space-y-4 rounded-xl border border-gray-100 bg-white p-4">
      <header className="space-y-2">
        <button onClick={onBack} className="inline-flex items-center gap-1 text-sm text-gray-500 hover:text-indigo-600 lg:hidden"><ArrowLeft className="rtl:-scale-x-100 h-4 w-4" /> {tr("All topics")}</button>
        <div className="flex items-start gap-2">
          <h3 className="min-w-0 flex-1 break-words text-base font-semibold text-gray-900" dir="auto">{d.title}</h3>
          {busy && <Loader2 className="mt-1 h-4 w-4 shrink-0 animate-spin text-gray-400" />}
          <button disabled={busy} aria-label={tr("Delete the discussion")} className={`${quiet} hover:!bg-red-50 hover:text-red-600`}
            onClick={() => {
              if (!window.confirm(tr("Delete \"{title}\" with all its messages? Assistants will not see it any more.", { title: d.title }))) return;
              void run(async () => { await discussionsService.remove(d.id); return null; });
            }}><Trash2 className="h-4 w-4" /></button>
        </div>
        <p className="flex flex-wrap items-center gap-2 text-xs text-gray-500">
          <StatusBadge status={d.status} />
          {d.priority === "High" && <span className="rounded-full bg-rose-50 px-2 py-0.5 font-medium text-rose-800">{tr("Important")}</span>}
          {d.place && <span dir="auto">{d.place}</span>}
        </p>
      </header>

      {edit ? (
        <form className="space-y-3 rounded-lg bg-gray-50 p-3"
          onSubmit={async (e) => { e.preventDefault(); if (await run(() => discussionsService.conclude(d.id, edit.status, edit.summary))) setEdit(null); }}>
          <label className="block text-xs text-gray-600">{tr("Where it stands")}
            <select value={edit.status} onChange={(e) => setEdit({ ...edit, status: e.target.value as DiscussionStatus })} className={`mt-1 ${field}`}>
              {STATUSES.map((s) => <option key={s.key} value={s.key}>{tr(s.label)}</option>)}
            </select>
          </label>
          <label className="block text-xs text-gray-600">{tr("Conclusion: what you came to and why")}
            <textarea rows={4} maxLength={2000} dir="auto" value={edit.summary} onChange={(e) => setEdit({ ...edit, summary: e.target.value })} className={`mt-1 ${field}`} />
          </label>
          <div className="flex gap-2">
            <button disabled={busy} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Save")}</button>
            <button type="button" onClick={() => setEdit(null)} className="rounded-lg px-4 py-2 text-sm text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
          </div>
        </form>
      ) : (
        <section className={`rounded-lg p-3 ${waits ? "bg-amber-50" : "bg-gray-50"}`}>
          <h4 className="text-xs font-semibold text-gray-700">{tr("Conclusion")}</h4>
          <p className="mt-1 whitespace-pre-line break-words text-sm text-gray-900" dir="auto">{d.summary ?? tr("Not written yet.")}</p>
          {d.summary && (
            <p className="mt-2 text-xs text-gray-600">
              {d.summaryBy}{d.summaryAt && `, ${when(d.summaryAt)}`} · {d.confirmed ? tr("confirmed by you") : tr("you have not confirmed it")}
            </p>
          )}
          <div className="mt-2 flex flex-wrap gap-1">
            {waits && (
              <button disabled={busy} onClick={() => run(() => discussionsService.conclude(d.id, d.status))}
                className="inline-flex items-center gap-1 rounded-lg bg-emerald-700 px-3 py-1.5 text-xs text-white hover:bg-emerald-800 disabled:opacity-60"><Check className="h-3.5 w-3.5" /> {tr("Confirm")}</button>
            )}
            {d.status !== "Open" && <button disabled={busy} onClick={() => run(() => discussionsService.conclude(d.id, "Open"))} className={quiet}>{tr("Reopen")}</button>}
            <button disabled={busy} onClick={() => setEdit({ status: d.status, summary: d.summary ?? "" })} className={quiet}><Pencil className="h-3.5 w-3.5" /> {d.summary ? tr("Change") : tr("Write it")}</button>
          </div>
        </section>
      )}

      <ol className="space-y-4">
        {messages.map((m) => (
          <li key={m.id} ref={m.id === target ? targetRef : undefined} className={`scroll-mt-4 border-s-2 ps-3 ${m.byUser ? "border-indigo-500" : "border-gray-200"}`}>
            <p className="flex flex-wrap items-center gap-2 text-xs text-gray-500">
              <b className="font-semibold text-gray-900" dir="auto">{m.byUser ? tr("You") : m.author}</b> {when(m.createdAt)}
              {m.id === firstNew && <span className="rounded-full bg-indigo-600 px-2 py-0.5 font-medium text-white">{tr("New message")}</span>}
              {m.conclusion && <>{tr("· conclusion")} <StatusBadge status={m.conclusion} /></>}
            </p>
            <p className="mt-1 whitespace-pre-line break-words text-sm leading-relaxed text-gray-800" dir="auto">{m.text}</p>
          </li>
        ))}
      </ol>

      <AskOpinion thread={thread} onAnswered={onAnswered} />

      <form className="space-y-2 border-t border-gray-100 pt-4"
        onSubmit={async (e) => { e.preventDefault(); if (await run(() => discussionsService.reply(d.id, reply))) setReply(""); }}>
        <label className="block text-xs text-gray-600">{tr("Your message")}
          <textarea required rows={3} maxLength={5000} dir="auto" value={reply} onChange={(e) => setReply(e.target.value)} className={`mt-1 ${field}`} />
        </label>
        <button disabled={busy || !reply.trim()} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Send")}</button>
      </form>
    </article>
  );
}
