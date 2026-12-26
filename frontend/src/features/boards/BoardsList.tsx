"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Loader2, Plus, Store, Tag, Trash2, Workflow } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { boardsService, type BoardSummary } from "@/services/boards.service";
import { notesService } from "@/services/notes.service";
import { apiError } from "@/services/projects.service";
import { israelDateTime } from "@/lib/israelTime";
import { TEMPLATES } from "./templates";

const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";

/**
 * The user's diagrams. With <paramref name="prospectId"/> (on a business page) only that business's, and a new
 * diagram is filed under it; otherwise all of them, and a new one can get a topic.
 */
export function BoardsList({ prospectId, prospectName }: { prospectId?: string; prospectName?: string }) {
  useLang();
  const router = useRouter();
  const [boards, setBoards] = useState<BoardSummary[] | null>(null);
  const [topics, setTopics] = useState<string[]>([]);
  const [creating, setCreating] = useState(false);
  const [title, setTitle] = useState("");
  const [template, setTemplate] = useState(prospectId ? "journey" : "blank");
  const [topic, setTopic] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    Promise.all([boardsService.list(prospectId ? { prospectId } : {}), prospectId ? Promise.resolve(null) : notesService.summary()])
      .then(([list, s]) => {
        if (cancelled) return;
        setBoards(list);
        const fromBoards = list.map((b) => b.topic).filter((t): t is string => !!t);
        setTopics([...new Set([...(s?.topics.map((t) => t.topic) ?? []), ...fromBoards])].sort((a, b) => a.localeCompare(b)));
      })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the diagrams."))); });
    return () => { cancelled = true; };
  }, [prospectId, reload]);

  async function create(e: React.FormEvent) {
    e.preventDefault();
    const t = TEMPLATES.find((x) => x.key === template) ?? TEMPLATES[0];
    setBusy(true);
    setError("");
    try {
      const b = await boardsService.create({
        title: title.trim() || (prospectName ? `${prospectName}: ${tr(t.name)}` : tr(t.name)),
        data: t.data(), prospectId: prospectId ?? null, topic: prospectId ? null : topic.trim() || null,
      });
      router.push(`/boards/${b.id}`);
    } catch (err) {
      setError(apiError(err, tr("Could not create the diagram.")));
      setBusy(false);
    }
  }

  async function remove(b: BoardSummary) {
    if (!window.confirm(tr("Delete the diagram “{title}” for good?", { title: b.title }))) return;
    try {
      await boardsService.remove(b.id);
      setReload((n) => n + 1);
    } catch (err) {
      setError(apiError(err, tr("Could not delete.")));
    }
  }

  return (
    <section className={prospectId ? "bg-white border border-gray-100 rounded-xl p-4 space-y-3" : "max-w-3xl space-y-4"}>
      <div className="flex items-center gap-2">
        {prospectId && (
          <div>
            <h2 className="text-sm font-semibold text-gray-900">{tr("Diagrams")}</h2>
            <p className="text-xs text-gray-500">{tr("Customer journey, money flow, “as is → to be”. Only you see them.")}</p>
          </div>
        )}
        {!prospectId && (
          <p className="text-sm text-gray-500">
            {tr("Draw how a business works — the client's path, the money, the process — and discuss any part with the model.")}
          </p>
        )}
        {!creating && (
          <button onClick={() => setCreating(true)}
            className="ms-auto shrink-0 inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border border-indigo-200 text-indigo-700 hover:bg-indigo-50">
            <Plus className="w-3.5 h-3.5" /> {tr("New diagram")}
          </button>
        )}
      </div>

      {creating && (
        <form onSubmit={create} className="border border-gray-100 rounded-lg p-3 space-y-2 bg-gray-50/60">
          <div className="grid gap-2 sm:grid-cols-2">
            {TEMPLATES.map((t) => (
              <label key={t.key} className={`flex gap-2 rounded-lg border px-3 py-2 cursor-pointer bg-white ${template === t.key ? "border-indigo-400 ring-1 ring-indigo-300" : "border-gray-200"}`}>
                <input type="radio" name="template" checked={template === t.key} onChange={() => setTemplate(t.key)} className="mt-0.5" />
                <span>
                  <span className="block text-sm font-medium text-gray-900">{tr(t.name)}</span>
                  <span className="block text-xs text-gray-500">{tr(t.hint)}</span>
                </span>
              </label>
            ))}
          </div>
          <input className={input} value={title} onChange={(e) => setTitle(e.target.value)} maxLength={150}
            placeholder={tr("Name (empty = “{x}{name}”)", { x: prospectName ? `${prospectName}: ` : "", name: tr(TEMPLATES.find((t) => t.key === template)?.name ?? "") })} />
          {!prospectId && (
            <>
              <input className={input} list="board-topics" value={topic} onChange={(e) => setTopic(e.target.value)} maxLength={100}
                placeholder={tr("Topic (optional), e.g. Dental clinics")} />
              <datalist id="board-topics">{topics.map((t) => <option key={t} value={t} />)}</datalist>
              <p className="text-xs text-gray-500">{tr("A diagram for one business is easier to start from its page in Prospects.")}</p>
            </>
          )}
          <div className="flex gap-2">
            <button type="submit" disabled={busy}
              className="inline-flex items-center gap-1 px-3 py-1.5 text-xs rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
              {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("Create and open")}
            </button>
            <button type="button" onClick={() => setCreating(false)} className="px-3 py-1.5 text-xs rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
          </div>
        </form>
      )}

      {error && <p className="text-sm text-red-700">{error}</p>}

      {boards === null ? (
        <div className="flex justify-center py-4"><Loader2 className="w-5 h-5 animate-spin text-gray-400" /></div>
      ) : boards.length === 0 ? (
        !creating && <p className="text-sm text-gray-500">{tr("No diagrams yet.")}</p>
      ) : (
        <ul className="space-y-2">
          {boards.map((b) => (
            <li key={b.id} className="flex items-center gap-3 bg-white border border-gray-100 rounded-xl px-4 py-3 hover:border-indigo-200">
              <Workflow className="w-4 h-4 text-indigo-500 shrink-0" />
              <Link href={`/boards/${b.id}`} className="min-w-0 flex-1">
                <span className="block text-sm font-medium text-gray-900 truncate">{b.title}</span>
                <span className="flex flex-wrap items-center gap-1.5 text-xs text-gray-500">
                  {tr("{blocks} blocks · {updatedAt}", { blocks: b.blocks, updatedAt: israelDateTime(b.updatedAt) })}
                  {!prospectId && b.prospectName && <span className="inline-flex items-center gap-0.5 text-emerald-700"><Store className="w-3 h-3" /> {b.prospectName}</span>}
                  {b.topic && <span className="inline-flex items-center gap-0.5 text-indigo-700"><Tag className="w-3 h-3" /> {b.topic}</span>}
                </span>
              </Link>
              <button onClick={() => remove(b)} className="p-1.5 rounded text-gray-400 hover:text-red-700 hover:bg-red-50" title={tr("Delete")}>
                <Trash2 className="w-3.5 h-3.5" />
              </button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
