"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import {
  Archive, ArchiveRestore, Bot, FolderInput, Inbox, Loader2, Mic, Pencil, RotateCw, Send, Store, Tag, Trash2,
} from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { notesService, type Note } from "@/services/notes.service";
import { prospectsService, type Prospect } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { israelDateTime } from "@/lib/israelTime";

const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";
const smallBtn = "inline-flex items-center gap-1 px-2 py-1 text-xs rounded-lg text-gray-500 hover:bg-gray-100 hover:text-gray-800 disabled:opacity-50";

interface Props {
  note: Note;
  /** The user's topics, offered when filing. */
  topics: string[];
  /** The note changed (null = deleted). */
  onChanged: (note: Note | null) => void;
  /** On a business page the business is known: the filing badge is not repeated. */
  hideBusiness?: boolean;
}

function duration(seconds?: number | null) {
  if (!seconds) return "";
  return seconds < 60 ? `${seconds}s` : `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
}

/** One note: text (editable), where it came from, the voice state, where it is filed and what can be done with it. */
export function NoteItem({ note: n, topics, onChanged, hideBusiness }: Props) {
  useLang();
  const [editing, setEditing] = useState(false);
  const [text, setText] = useState(n.text);
  const [filing, setFiling] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function act(action: () => Promise<Note | null>) {
    setBusy(true);
    setError("");
    try {
      onChanged(await action());
      return true;
    } catch (e) {
      setError(apiError(e, tr("Could not save.")));
      return false;
    } finally {
      setBusy(false);
    }
  }

  const voice = n.source === "TelegramVoice";
  const waiting = n.voiceState === "Pending";

  return (
    <li className={`bg-white border rounded-xl px-4 py-3 space-y-2 ${n.isArchived ? "border-gray-100 opacity-75" : "border-gray-100"}`}>
      <div className="flex flex-wrap items-center gap-1.5 text-xs text-gray-500">
        <span className="font-medium text-gray-700">{israelDateTime(n.createdAt)}</span>
        {n.source === "Telegram" && <span className="inline-flex items-center gap-0.5" title={tr("Sent to the Telegram bot")}><Send className="rtl:-scale-x-100 w-3 h-3" /> {tr("Telegram")}</span>}
        {n.source === "Assistant" && <span className="inline-flex items-center gap-0.5" title={tr("Added by an AI assistant (Settings → AI assistants)")}><Bot className="w-3 h-3" /> {tr("Assistant")}</span>}
        {voice && <span className="inline-flex items-center gap-0.5" title={tr("Voice message to the Telegram bot")}><Mic className="w-3 h-3" /> {tr("Voice {voiceSeconds}", { voiceSeconds: duration(n.voiceSeconds) })}</span>}
        {!hideBusiness && n.prospectId && (
          <Link href={`/prospects/${n.prospectId}`} className="inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded bg-emerald-50 text-emerald-700 hover:bg-emerald-100">
            <Store className="w-3 h-3" /> {n.prospectName ?? tr("Business")}
          </Link>
        )}
        {n.topic && <span className="inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded bg-indigo-50 text-indigo-700"><Tag className="w-3 h-3" /> {n.topic}</span>}
        {n.isArchived && <span className="px-1.5 py-0.5 rounded bg-gray-100 text-gray-600">{tr("Archived")}</span>}
      </div>

      {waiting && (
        <p className="inline-flex items-center gap-1.5 text-sm text-gray-500">
          <Loader2 className="w-3.5 h-3.5 animate-spin" /> {tr("Turning the voice message into text…")}
        </p>
      )}
      {n.voiceState === "Failed" && (
        <div className="flex flex-wrap items-center gap-2 text-xs text-amber-800 bg-amber-50 rounded-lg px-2.5 py-1.5">
          <span>{tr("Not turned into text{x}. The voice is still in your Telegram chat with the bot.", { x: n.voiceError ? `: ${trServer(n.voiceError)}` : "" })}</span>
          <button disabled={busy} onClick={() => act(() => notesService.transcribe(n.id))} className="inline-flex items-center gap-1 font-medium text-amber-900 hover:underline">
            <RotateCw className="w-3 h-3" /> {tr("Try again")}
          </button>
        </div>
      )}

      {editing ? (
        <div className="space-y-1.5">
          <textarea autoFocus rows={Math.min(10, Math.max(3, text.split("\n").length + 1))} className={input} value={text} onChange={(e) => setText(e.target.value)} />
          <div className="flex gap-2">
            <button disabled={busy} onClick={async () => {
              if (await act(() => notesService.update(n.id, { text: text.trim(), prospectId: n.prospectId, topic: n.topic }))) setEditing(false);
            }} className="px-3 py-1.5 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Save")}</button>
            <button onClick={() => { setEditing(false); setText(n.text); }} className="px-3 py-1.5 text-xs rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
          </div>
        </div>
      ) : (
        n.text && <p className="text-sm text-gray-800 whitespace-pre-line break-words">{n.text}</p>
      )}

      {filing && (
        <FilePanel note={n} topics={topics} busy={busy} onCancel={() => setFiling(false)}
          onSave={async (prospectId, topic) => {
            if (await act(() => notesService.update(n.id, { text: n.text, prospectId, topic }))) setFiling(false);
          }} />
      )}

      {error && <p className="text-xs text-red-700">{error}</p>}

      {!editing && !filing && (
        <div className="flex flex-wrap items-center gap-1 -ms-2">
          {!n.isArchived && (
            <button onClick={() => setFiling(true)} className={`${smallBtn} text-indigo-700 hover:bg-indigo-50 hover:text-indigo-800`}>
              <FolderInput className="w-3.5 h-3.5" /> {n.inInbox ? tr("File under…") : tr("Move…")}
            </button>
          )}
          {!n.isArchived && !n.inInbox && (
            <button disabled={busy} onClick={() => act(() => notesService.update(n.id, { text: n.text, prospectId: null, topic: null }))} className={smallBtn}>
              <Inbox className="w-3.5 h-3.5" /> {tr("Back to Inbox")}
            </button>
          )}
          {!waiting && (
            <button onClick={() => { setText(n.text); setEditing(true); }} className={smallBtn}>
              <Pencil className="w-3.5 h-3.5" /> {tr("Edit")}
            </button>
          )}
          {n.isArchived ? (
            <button disabled={busy} onClick={() => act(() => notesService.unarchive(n.id))} className={smallBtn}>
              <ArchiveRestore className="w-3.5 h-3.5" /> {tr("Restore")}
            </button>
          ) : (
            <button disabled={busy} onClick={() => act(() => notesService.archive(n.id))} className={smallBtn} title={tr("Dealt with: out of the lists, kept in Archive")}>
              <Archive className="w-3.5 h-3.5" /> {tr("Archive")}
            </button>
          )}
          <button disabled={busy} onClick={() => {
            if (window.confirm(tr("Delete this note for good? It cannot be brought back."))) act(async () => { await notesService.remove(n.id); return null; });
          }} className={`${smallBtn} ms-auto hover:text-red-700 hover:bg-red-50`}>
            <Trash2 className="w-3.5 h-3.5" /> {tr("Delete")}
          </button>
        </div>
      )}
    </li>
  );
}

/** Files a note under a business (found by name) or under a topic (an existing one or a new one). */
function FilePanel({ note, topics, busy, onCancel, onSave }: {
  note: Note; topics: string[]; busy: boolean; onCancel: () => void;
  onSave: (prospectId: string | null, topic: string | null) => void;
}) {
  useLang();
  const [kind, setKind] = useState<"business" | "topic">(note.prospectId ? "business" : "topic");
  const [topic, setTopic] = useState(note.topic ?? "");
  const [q, setQ] = useState("");
  const [found, setFound] = useState<Prospect[] | null>(null);

  useEffect(() => {
    if (kind !== "business" || q.trim().length < 2) return;
    let cancelled = false;
    const t = setTimeout(() => {
      prospectsService.list({ q: q.trim() })
        .then((list) => { if (!cancelled) setFound(list.slice(0, 8)); })
        .catch(() => { if (!cancelled) setFound([]); });
    }, 250);
    return () => { cancelled = true; clearTimeout(t); };
  }, [q, kind]);

  const tab = (k: typeof kind, label: string) => (
    <button type="button" onClick={() => setKind(k)}
      className={`px-2.5 py-1 text-xs rounded-lg ${kind === k ? "bg-indigo-600 text-white" : "text-gray-600 hover:bg-gray-100"}`}>{label}</button>
  );

  return (
    <div className="border border-indigo-100 bg-indigo-50/40 rounded-lg p-3 space-y-2">
      <div className="flex gap-1">{tab("topic", tr("Topic"))}{tab("business", tr("Business"))}</div>
      {kind === "topic" ? (
        <form onSubmit={(e) => { e.preventDefault(); if (topic.trim()) onSave(null, topic.trim()); }} className="space-y-2">
          {topics.length > 0 && (
            <div className="flex flex-wrap gap-1">
              {topics.map((t) => (
                <button key={t} type="button" disabled={busy} onClick={() => onSave(null, t)}
                  className="px-2 py-0.5 text-xs rounded-full border border-indigo-200 bg-white text-indigo-700 hover:bg-indigo-50">{t}</button>
              ))}
            </div>
          )}
          <div className="flex gap-2">
            <input autoFocus maxLength={100} className={input} value={topic} onChange={(e) => setTopic(e.target.value)}
              placeholder={topics.length ? tr("Or a new topic") : tr("A topic, e.g. Dental clinics, Learning, Ideas")} />
            <button type="submit" disabled={busy || !topic.trim()} className="px-3 py-1.5 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Save")}</button>
          </div>
        </form>
      ) : (
        <div className="space-y-1.5">
          <input autoFocus className={input} value={q} onChange={(e) => { setQ(e.target.value); if (e.target.value.trim().length < 2) setFound(null); }}
            placeholder={tr("Business name (from Prospects)")} />
          {found !== null && (found.length === 0 ? (
            <p className="text-xs text-gray-500">{tr("No business with that name. Add it in Prospects first.")}</p>
          ) : (
            <ul className="bg-white border border-gray-100 rounded-lg divide-y divide-gray-50">
              {found.map((p) => (
                <li key={p.id}>
                  <button type="button" disabled={busy} onClick={() => onSave(p.id, null)}
                    className="w-full text-start px-3 py-1.5 text-sm hover:bg-indigo-50">
                    {p.name}<span className="text-xs text-gray-500">{p.city ? ` · ${p.city}` : ""}{p.groupName ? ` · ${p.groupName}` : ""}</span>
                  </button>
                </li>
              ))}
            </ul>
          ))}
        </div>
      )}
      <button type="button" onClick={onCancel} className="px-2 py-1 text-xs rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
    </div>
  );
}

/** A box to write a note quickly. Ctrl+Enter saves. */
export function QuickNote({ prospectId, placeholder, onSaved }: { prospectId?: string; placeholder: string; onSaved: (n: Note) => void }) {
  useLang();
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function save() {
    if (!text.trim() || busy) return;
    setBusy(true);
    setError("");
    try {
      onSaved(await notesService.create({ text: text.trim(), prospectId: prospectId ?? null }));
      setText("");
    } catch (e) {
      setError(apiError(e, tr("Could not save the note.")));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={(e) => { e.preventDefault(); save(); }} className="space-y-1.5">
      <textarea rows={2} className={input} value={text} onChange={(e) => setText(e.target.value)} placeholder={placeholder}
        onKeyDown={(e) => { if (e.key === "Enter" && (e.ctrlKey || e.metaKey)) { e.preventDefault(); save(); } }} />
      <div className="flex items-center gap-2">
        <button type="submit" disabled={busy || !text.trim()}
          className="inline-flex items-center gap-1 px-3 py-1.5 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
          {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Save note")}
        </button>
        <span className="text-xs text-gray-400">{tr("Ctrl+Enter")}</span>
        {error && <span className="text-xs text-red-700">{error}</span>}
      </div>
    </form>
  );
}
