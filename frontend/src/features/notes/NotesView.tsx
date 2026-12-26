"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { Archive, Inbox, Layers, Loader2, Search, Send, Tag } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { notesService, type Note, type NotesSummary, type NotesView as View } from "@/services/notes.service";
import { apiError } from "@/services/projects.service";
import { NoteItem, QuickNote } from "./NoteItem";

/** What is shown: one of the views, or the notes of one topic. */
type Filter = { view: View } | { topic: string };

/**
 * Inbox: thoughts written here or sent to the Telegram bot (text or voice) wait here until they are filed under
 * a business or a topic, or archived. Topics and the archive are one click away.
 */
export function NotesView() {
  useLang();
  const [filter, setFilter] = useState<Filter>({ view: "inbox" });
  const [q, setQ] = useState("");
  const [query, setQuery] = useState("");
  const [notes, setNotes] = useState<Note[] | null>(null);
  const [summary, setSummary] = useState<NotesSummary | null>(null);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    const t = setTimeout(() => setQuery(q.trim()), 300);
    return () => clearTimeout(t);
  }, [q]);

  useEffect(() => {
    let cancelled = false;
    const params = "topic" in filter ? { topic: filter.topic, view: "active" as View } : { view: filter.view };
    Promise.all([notesService.list({ ...params, q: query || undefined }), notesService.summary()])
      .then(([list, s]) => { if (!cancelled) { setNotes(list); setSummary(s); setError(""); } })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the notes."))); });
    return () => { cancelled = true; };
  }, [filter, query, reload]);

  // A voice message is being turned into text: look again in a few seconds
  const waiting = notes?.some((n) => n.voiceState === "Pending") ?? false;
  useEffect(() => {
    if (!waiting) return;
    const t = setInterval(() => setReload((n) => n + 1), 5000);
    return () => clearInterval(t);
  }, [waiting]);

  const refresh = useCallback(() => setReload((n) => n + 1), []);
  const topics = summary?.topics.map((t) => t.topic) ?? [];
  const isView = (v: View) => "view" in filter && filter.view === v;

  const chip = (active: boolean, onClick: () => void, children: React.ReactNode, key?: string) => (
    <button key={key} onClick={onClick}
      className={`inline-flex items-center gap-1 px-3 py-1.5 text-sm rounded-lg border transition-colors ${
        active ? "bg-indigo-600 border-indigo-600 text-white" : "bg-white border-gray-200 text-gray-700 hover:border-indigo-300"
      }`}>{children}</button>
  );

  return (
    <div className="max-w-3xl space-y-4">
      <div className="flex flex-wrap gap-2">
        {chip(isView("inbox"), () => setFilter({ view: "inbox" }), <><Inbox className="w-4 h-4" /> {tr("Inbox{x}", { x: summary ? ` · ${summary.inbox}` : "" })}</>)}
        {summary?.topics.map((t) => chip("topic" in filter && filter.topic === t.topic, () => setFilter({ topic: t.topic }),
          <><Tag className="w-3.5 h-3.5" /> {t.topic} · {t.count}</>, t.topic))}
        {chip(isView("active"), () => setFilter({ view: "active" }), <><Layers className="w-4 h-4" /> {tr("All")}</>)}
        {chip(isView("archived"), () => setFilter({ view: "archived" }), <><Archive className="w-4 h-4" /> {tr("Archive")}</>)}
      </div>

      {isView("inbox") && (
        <section className="bg-white border border-gray-100 rounded-xl p-4 space-y-2">
          <QuickNote placeholder={tr("A thought, an idea, something to check — write it down, sort it later")} onSaved={refresh} />
          <p className="flex items-center gap-1.5 text-xs text-gray-500">
            <Send className="rtl:-scale-x-100 w-3.5 h-3.5" />
            {tr("From the phone: send text or a voice message to the Smart CRM bot in Telegram — it lands here, voice already as text.")}
            <Link href="/settings" className="text-indigo-600 hover:underline">{tr("Connect Telegram")}</Link>
          </p>
        </section>
      )}

      <div className="relative">
        <Search className="w-4 h-4 text-gray-400 absolute start-3 top-1/2 -translate-y-1/2" />
        <input value={q} onChange={(e) => setQ(e.target.value)} placeholder={tr("Find in notes")}
          className="w-full ps-9 pe-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500" />
      </div>

      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}

      {notes === null ? (
        <div className="flex justify-center py-8"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>
      ) : notes.length === 0 ? (
        <p className="text-sm text-gray-500 py-6 text-center">
          {query ? tr("Nothing found.") : isView("inbox") ? tr("Inbox is empty: everything is sorted.") : isView("archived") ? tr("Nothing archived yet.") : tr("No notes here yet.")}
        </p>
      ) : (
        <ul className="space-y-2">
          {notes.map((n) => <NoteItem key={`${n.id}:${n.updatedAt}`} note={n} topics={topics} onChanged={refresh} />)}
        </ul>
      )}
    </div>
  );
}

/** The notes filed under one business, on its page; a new note written here is filed under it at once. */
export function ProspectNotes({ prospectId }: { prospectId: string }) {
  useLang();
  const [notes, setNotes] = useState<Note[] | null>(null);
  const [topics, setTopics] = useState<string[]>([]);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    Promise.all([notesService.list({ prospectId }), notesService.summary()])
      .then(([list, s]) => { if (!cancelled) { setNotes(list); setTopics(s.topics.map((t) => t.topic)); } })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the notes."))); });
    return () => { cancelled = true; };
  }, [prospectId, reload]);

  const refresh = useCallback(() => setReload((n) => n + 1), []);

  return (
    <section className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div>
        <h2 className="text-sm font-semibold text-gray-900">{tr("My notes")}</h2>
        <p className="text-xs text-gray-500">{tr("Only you see them. Notes from the Inbox can be filed here too.")}</p>
      </div>
      <QuickNote prospectId={prospectId} placeholder={tr("A thought about this business")} onSaved={refresh} />
      {error && <p className="text-sm text-red-700">{error}</p>}
      {notes === null ? (
        <div className="flex justify-center py-4"><Loader2 className="w-5 h-5 animate-spin text-gray-400" /></div>
      ) : notes.length > 0 && (
        <ul className="space-y-2">
          {notes.map((n) => <NoteItem key={`${n.id}:${n.updatedAt}`} note={n} topics={topics} onChanged={refresh} hideBusiness />)}
        </ul>
      )}
    </section>
  );
}
