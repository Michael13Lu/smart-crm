"use client";

import { useEffect, useRef, useState } from "react";
import { Copy, Loader2, Sparkles } from "lucide-react";
import { useReplies } from "@/components/layout/replies-context";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { apiError } from "@/services/projects.service";
import { discussionsService, type Advisers, type DiscussionThread } from "@/services/discussions.service";

const quiet = "inline-flex items-center gap-1.5 rounded-lg border border-gray-200 bg-white px-3 py-1.5 text-xs text-gray-700 hover:border-indigo-300 hover:text-indigo-700 disabled:opacity-60";

/** Buttons that make a free model read the topic and answer in it, and a request to paste into the chat of any other assistant. */
export function AskOpinion({ thread, onAnswered }: { thread: DiscussionThread; onAnswered: (thread: DiscussionThread) => void }) {
  useLang();
  const { refresh } = useReplies();
  const { id, title } = thread.discussion;
  const [models, setModels] = useState<Advisers | null>(null);
  /** The providers being asked. */
  const [asking, setAsking] = useState<string[] | null>(null);
  const [problem, setProblem] = useState("");
  const [copied, setCopied] = useState(false);
  const shown = useRef(true);

  useEffect(() => {
    shown.current = true;
    discussionsService.advisers().then((m) => { if (shown.current) setModels(m); }).catch(() => { /* without the buttons the topic works as before */ });
    return () => { shown.current = false; };
  }, []);

  async function ask(providers: string[]) {
    setAsking(providers);
    setProblem("");
    try {
      const { thread: answered, failed } = await discussionsService.ask(id, providers);
      // Left the topic meanwhile: the answers wait on the bell
      if (!shown.current) return;
      if (failed.length) setProblem(failed.map((f) => tr("{name} did not answer: {reason}", { name: f.name, reason: trServer(f.reason) })).join("\n"));
      if (failed.length < providers.length) onAnswered(await discussionsService.read(answered.discussion.id));
      const left = await discussionsService.advisers();
      if (shown.current) setModels(left);
    } catch (e) {
      if (shown.current) setProblem(apiError(e, tr("That did not work. Try again.")));
    } finally {
      if (shown.current) setAsking(null);
      refresh();
    }
  }

  async function copy() {
    try {
      await navigator.clipboard.writeText(tr("Open Smart CRM through MCP and read the discussion \"{title}\" (id {id}). Write your opinion in it with reply_to_discussion: what you agree with, what you do not and why. If you cannot write there, give me the text here.", { title, id }));
      setCopied(true);
    } catch {
      setProblem(tr("That did not work. Try again."));
    }
  }

  const left = models?.left ?? 0;
  const all = models?.advisers ?? [];
  const names = (providers: string[]) => all.filter((a) => providers.includes(a.provider)).map((a) => a.name).join(", ");
  return (
    <section className="space-y-2 rounded-lg bg-gray-50 p-3">
      <h4 className="text-xs font-semibold text-gray-700">{tr("Ask for an opinion")}</h4>
      <div className="flex flex-wrap gap-2">
        {all.map((a) => (
          <button key={a.provider} type="button" disabled={!!asking || left < 1} onClick={() => ask([a.provider])} className={quiet}><Sparkles className="h-3.5 w-3.5 text-indigo-500" /> {a.name}</button>
        ))}
        {all.length > 1 && <button type="button" disabled={!!asking || left < all.length} onClick={() => ask(all.map((a) => a.provider))} className={quiet}><Sparkles className="h-3.5 w-3.5 text-indigo-500" /> {tr("All at once")}</button>}
        <button type="button" onClick={copy} className={quiet}><Copy className="h-3.5 w-3.5" /> {copied ? tr("Copied: paste it in the chat") : tr("Copy a request for ChatGPT, Claude or Muse")}</button>
      </div>
      {asking && <p role="status" className="flex items-center gap-2 text-xs text-gray-700"><Loader2 className="h-3.5 w-3.5 animate-spin" /> {tr("{names}: reading the topic. You may leave, the answer will show on the bell.", { names: names(asking) })}</p>}
      {problem && <p role="alert" className="whitespace-pre-line text-xs text-red-700">{problem}</p>}
      {all.length > 0 && <p className="text-xs text-gray-500">{tr("One press, one answer. The topic's text goes to {names}: leave out personal data. Answers left for 24 hours: {n}.", { names: names(all.map((a) => a.provider)), n: left })}</p>}
    </section>
  );
}
