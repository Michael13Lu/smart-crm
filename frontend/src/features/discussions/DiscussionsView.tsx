"use client";

import { useEffect, useState } from "react";
import { useSearchParams } from "next/navigation";
import { Loader2, MessagesSquare, Plus } from "lucide-react";
import { useReplies } from "@/components/layout/replies-context";
import { msg, tr, useLang } from "@/lib/i18n";
import { apiError } from "@/services/projects.service";
import { discussionsService, type Discussion, type DiscussionStatus, type DiscussionThread } from "@/services/discussions.service";
import { Thread } from "./Thread";
import { StatusBadge, when } from "./shared";

const FILTERS: { key: "active" | DiscussionStatus | "all"; label: string }[] = [
  { key: "active", label: msg("Active") }, { key: "Done", label: msg("Done") }, { key: "Declined", label: msg("Declined") }, { key: "all", label: msg("All") },
];
const field = "w-full rounded-lg border border-gray-200 bg-white px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-indigo-500";

/** Topics the user talks over with his AI assistants and the developer: the list, and the chosen conversation beside it. */
export function DiscussionsView() {
  useLang();
  const params = useSearchParams();
  const topic = params.get("topic");
  const message = params.get("message");
  const { refresh } = useReplies();
  const [list, setList] = useState<Discussion[] | null>(null);
  const [thread, setThread] = useState<DiscussionThread | null>(null);
  const [filter, setFilter] = useState<(typeof FILTERS)[number]["key"]>("active");
  const [draft, setDraft] = useState<{ title: string; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    discussionsService.list().then(setList).catch((e) => setError(apiError(e, tr("Could not load the discussions."))));
  }, []);

  // A notification opens its topic, also when this page is already open
  useEffect(() => {
    if (!topic) return;
    let current = true;
    discussionsService.read(topic)
      .then(async (t) => {
        if (!current) return;
        setDraft(null);
        setThread(t);
        refresh();
        const topics = await discussionsService.list();
        if (current) setList(topics);
      })
      .catch((e) => { if (current) setError(apiError(e, tr("Could not load the discussions."))); });
    return () => { current = false; };
  }, [topic, message, refresh]);

  /** Runs a change that returns the conversation and shows it. False = it failed and what was typed must stay. */
  async function run(action: () => Promise<DiscussionThread | null>) {
    setBusy(true);
    setError("");
    try {
      const t = await action();
      setThread(t);
      refresh();
      setList(await discussionsService.list());
      return true;
    } catch (e) {
      setError(apiError(e, tr("That did not work. Try again.")));
      return false;
    } finally {
      setBusy(false);
    }
  }

  /** Models answered in the open conversation. */
  function onAnswered(t: DiscussionThread) {
    setThread((open) => (open?.discussion.id === t.discussion.id ? t : open));
    discussionsService.list().then(setList).catch(() => { /* the conversation itself is shown */ });
  }

  // What has something new stays in sight whatever its status
  const shown = list?.filter((d) => filter === "all" || d.status === filter || (filter === "active" && (d.status === "Open" || d.status === "Decided" || d.new > 0)))
    .sort((a, b) => Number(b.new > 0) - Number(a.new > 0));

  return (
    <div className="max-w-6xl space-y-4">
      <div className="space-y-1 rounded-xl border border-gray-100 bg-white p-4">
        <h2 className="inline-flex items-center gap-2 text-base font-semibold text-gray-900"><MessagesSquare className="h-5 w-5 text-indigo-500" /> {tr("Discussions")}</h2>
        <p className="text-sm text-gray-600">
          {tr("You, your AI assistants and the developer (Claude Code) talk topics over here, so that each of them sees what was decided with the others. New replies show on the bell. Assistants are not told: say to one “look at the discussions”. You decide: confirm a conclusion or reopen it.")}
        </p>
      </div>
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      <div className="grid items-start gap-4 lg:grid-cols-[20rem_minmax(0,1fr)]">
        <div className={`space-y-3 ${thread || draft ? "hidden lg:block" : ""}`}>
          <div className="flex flex-wrap items-center gap-1">
            {FILTERS.map((f) => (
              <button key={f.key} onClick={() => setFilter(f.key)} aria-pressed={filter === f.key}
                className={`rounded-lg px-3 py-1.5 text-xs ${filter === f.key ? "bg-gray-900 text-surface" : "bg-white text-gray-700 hover:bg-gray-100"}`}>{tr(f.label)}</button>
            ))}
            <button onClick={() => { setThread(null); setDraft({ title: "", text: "" }); }}
              className="ms-auto inline-flex items-center gap-1 rounded-lg bg-indigo-600 px-3 py-1.5 text-xs text-white hover:bg-indigo-700"><Plus className="h-3.5 w-3.5" /> {tr("New topic")}</button>
          </div>
          {!list && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}
          {shown?.length === 0 && <p className="rounded-xl border border-dashed border-gray-200 p-4 text-sm text-gray-500">{tr("Nothing here yet.")}</p>}
          <ul className="space-y-2">
            {shown?.map((d) => (
              <li key={d.id}>
                <button disabled={busy} aria-current={thread?.discussion.id === d.id} onClick={() => { setDraft(null); void run(() => discussionsService.read(d.id)); }}
                  className={`w-full rounded-xl border bg-white p-3 text-start hover:border-indigo-300 ${thread?.discussion.id === d.id ? "border-indigo-500" : "border-gray-100"}`}>
                  <span className="flex items-start gap-2">
                    <span className={`min-w-0 flex-1 break-words text-sm text-gray-900 ${d.new > 0 ? "font-semibold" : "font-medium"}`} dir="auto">{d.title}</span>
                    {d.new > 0 && <span className="shrink-0 rounded-full bg-indigo-600 px-2 py-0.5 text-xs font-medium text-white">{tr("{new} new", { new: d.new })}</span>}
                  </span>
                  <span className="mt-2 flex flex-wrap items-center gap-2 text-xs text-gray-500">
                    <StatusBadge status={d.status} /> {tr("{n} message|{n} messages", { n: d.messages })} · {when(d.lastMessageAt)}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </div>

        {draft ? (
          <form className="space-y-3 rounded-xl border border-gray-100 bg-white p-4"
            onSubmit={async (e) => { e.preventDefault(); if (await run(() => discussionsService.start(draft.title, draft.text))) setDraft(null); }}>
            <h3 className="text-sm font-semibold text-gray-900">{tr("New topic")}</h3>
            <label className="block text-xs text-gray-600">{tr("Topic in one line")}
              <input required maxLength={150} dir="auto" value={draft.title} onChange={(e) => setDraft({ ...draft, title: e.target.value })} className={`mt-1 ${field}`} />
            </label>
            <label className="block text-xs text-gray-600">{tr("What you want to talk over")}
              <textarea required rows={5} maxLength={5000} dir="auto" value={draft.text} onChange={(e) => setDraft({ ...draft, text: e.target.value })} className={`mt-1 ${field}`} />
            </label>
            <div className="flex gap-2">
              <button disabled={busy} className="rounded-lg bg-indigo-600 px-4 py-2 text-sm text-white hover:bg-indigo-700 disabled:opacity-60">{tr("Start")}</button>
              <button type="button" onClick={() => setDraft(null)} className="rounded-lg px-4 py-2 text-sm text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
            </div>
          </form>
        ) : thread ? (
          <Thread key={thread.discussion.id} from={thread.discussion.id === topic ? message : null} thread={thread} busy={busy} run={run} onAnswered={onAnswered} onBack={() => setThread(null)} />
        ) : (
          <p className="hidden rounded-xl border border-dashed border-gray-200 p-8 text-center text-sm text-gray-500 lg:block">{tr("Choose a topic to read it.")}</p>
        )}
      </div>
    </div>
  );
}
