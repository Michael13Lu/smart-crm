"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, Copy, ExternalLink, Eye, EyeOff, Link2, Loader2, MonitorSmartphone, Pencil, Plus, Trash2 } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { useAuth } from "@/lib/auth-context";
import { apiError } from "@/services/projects.service";
import { demosService, type Demo, type SaveDemo } from "@/services/demos.service";
import { prospectGroupsService, type ProspectGroup } from "@/services/prospects.service";
import { DemoEditor } from "./DemoEditor";
import { refreshDemo } from "./refresh";
import { EMPTY_DEMO, STARTERS } from "./starters";

type Draft = { id?: string; oldSlug?: string; body: SaveDemo };

/** Example pages of invented businesses, group by group: make, change, publish, and copy the link to show. */
export function DemosView() {
  useLang();
  const { isManager } = useAuth();
  const [groups, setGroups] = useState<ProspectGroup[]>([]);
  const [demos, setDemos] = useState<Demo[] | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [choosing, setChoosing] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    Promise.all([prospectGroupsService.list(), demosService.list()])
      .then(([g, d]) => { setGroups(g); setDemos(d); })
      .catch((e) => setError(apiError(e, tr("Could not load the demos."))));
  }, []);

  /** Saves, then has the public page (old and new address) read the new version. Throws what went wrong. */
  async function save(d: Draft) {
    if (d.id) await demosService.update(d.id, d.body);
    else await demosService.create(d.body);
    await refresh(d.oldSlug, d.body.slug);
    setDemos(await demosService.list());
  }

  /** Not worth failing a saved change: without it the public page catches up in a minute. */
  async function refresh(...slugs: (string | undefined)[]) {
    for (const s of new Set(slugs.filter(Boolean))) await refreshDemo(s!).catch(() => {});
  }

  async function run(id: string, action: () => Promise<unknown>) {
    setBusy(id);
    setError("");
    try {
      await action();
    } catch (e) {
      setError(apiError(e, tr("Could not save the demo.")));
    } finally {
      setBusy(null);
    }
  }

  const bodyOf = ({ groupId, title, slug, isPublished, content }: Demo): SaveDemo => ({ groupId, title, slug, isPublished, content });

  if (draft) {
    return (
      <DemoEditor groups={groups} initial={draft.body} isNew={!draft.id} onCancel={() => setDraft(null)}
        onSave={async (body) => { await save({ ...draft, body }); setDraft(null); }} />
    );
  }

  const ids = new Set(demos?.map((d) => d.groupId ?? "any"));
  const sections = [
    { key: "any", name: tr("For any business") },
    ...groups.filter((g) => g.isActive || ids.has(g.id)).map((g) => ({ key: g.id, name: g.name })),
  ].sort((a, b) => Number(ids.has(b.key)) - Number(ids.has(a.key))); // what exists comes before the empty groups
  const btn = "inline-flex items-center gap-1 rounded-lg px-2 py-1.5 text-xs text-gray-600 hover:bg-gray-100 disabled:opacity-60";

  return (
    <div className="max-w-5xl space-y-4">
      <Link href="/prospects" className="inline-flex items-center gap-1 text-sm text-gray-500 hover:text-indigo-600">
        <ArrowLeft className="rtl:-scale-x-100 h-4 w-4" /> {tr("Prospects")}
      </Link>
      <div className="space-y-1 rounded-xl border border-gray-100 bg-white p-4">
        <h2 className="inline-flex items-center gap-2 text-base font-semibold text-gray-900"><MonitorSmartphone className="h-5 w-5 text-indigo-500" /> {tr("Demos")}</h2>
        <p className="text-sm text-gray-600">
          {tr("Example pages of invented businesses, one or more for each group. Show the link to a real business so that it sees what it could have. Anyone with the link can open a published demo; a hidden one opens for nobody. Assistants prepare demos hidden: only you publish.")}
        </p>
      </div>
      {error && <p className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      {!demos && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}

      {demos && sections.map((s) => {
        const items = demos.filter((d) => (d.groupId ?? "any") === s.key);
        const groupId = s.key === "any" ? null : s.key;
        const published = items.filter((d) => d.isPublished).length;
        // Green: there is a demo to show; amber: only hidden ones, still to publish
        const look = published > 0 ? { box: "border-emerald-300 bg-emerald-50/60 border-s-4 border-s-emerald-500", badge: "bg-emerald-600 text-white" }
          : items.length > 0 ? { box: "border-amber-300 bg-amber-50/60 border-s-4 border-s-amber-400", badge: "bg-amber-200 text-amber-950" }
          : { box: "border-gray-100 bg-white", badge: "" };
        const start = (title: string, slug: string, content: SaveDemo["content"]) => {
          setChoosing(null);
          setDraft({ body: { groupId, title, slug: demos.some((d) => d.slug === slug) ? "" : slug, isPublished: false, content } });
        };
        return (
          <section key={s.key} className={`rounded-xl border p-4 ${look.box}`}>
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex flex-wrap items-center gap-2">
                <h3 className="text-sm font-semibold text-gray-900" dir="auto">{s.name}</h3>
                {items.length > 0 && (
                  <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${look.badge}`}>
                    {published > 0 ? tr("{n} demo to show|{n} demos to show", { n: published }) : tr("{n} hidden", { n: items.length })}
                  </span>
                )}
              </div>
              {isManager && (
                <button onClick={() => setChoosing(choosing === s.key ? null : s.key)} aria-expanded={choosing === s.key}
                  className="inline-flex items-center gap-1 rounded-lg border border-dashed border-gray-300 px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50">
                  <Plus className="h-3.5 w-3.5" /> {tr("Add demo")}
                </button>
              )}
            </div>
            {choosing === s.key && (
              <div className="mt-3 flex flex-wrap items-center gap-2 rounded-lg bg-gray-50 p-3 text-xs">
                <span className="text-gray-600">{tr("Start from:")}</span>
                {STARTERS.map((x) => (
                  <button key={x.key} onClick={() => start(x.name, x.slug, x.content)} className="rounded-lg bg-indigo-600 px-3 py-1.5 text-white hover:bg-indigo-700">{x.name}</button>
                ))}
                <button onClick={() => start("", "", EMPTY_DEMO)} className="rounded-lg border border-gray-200 bg-white px-3 py-1.5 text-gray-700 hover:bg-gray-100">{tr("Empty page")}</button>
              </div>
            )}
            {items.length === 0 && choosing !== s.key && <p className="mt-1 text-sm text-gray-400">{tr("No demos yet.")}</p>}
            <div className="divide-y divide-gray-100">
              {items.map((d) => (
                <div key={d.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 py-3">
                  <div className="min-w-0 flex-1 basis-56">
                    <p className="flex items-center gap-2 text-sm font-medium text-gray-900">
                      <span className="truncate" dir="auto">{d.title}</span>
                      <span className={`shrink-0 rounded-full px-2 py-0.5 text-xs ${d.isPublished ? "bg-emerald-50 text-emerald-800" : "bg-gray-100 text-gray-600"}`}>{d.isPublished ? tr("Published") : tr("Hidden")}</span>
                    </p>
                    <p className="truncate text-xs text-gray-500">{tr("/demo/{slug}", { slug: d.slug })}</p>
                  </div>
                  <div className="flex flex-wrap items-center">
                    {busy === d.id && <Loader2 className="h-3.5 w-3.5 animate-spin text-gray-400" />}
                    {d.isPublished && <DemoLinks slug={d.slug} className={btn} />}
                    {isManager && (
                      <>
                        <button className={btn} disabled={busy !== null}
                          onClick={() => run(d.id, () => save({ id: d.id, body: { ...bodyOf(d), isPublished: !d.isPublished } }))}>
                          {d.isPublished ? <><EyeOff className="h-3.5 w-3.5" /> {tr("Hide")}</> : <><Eye className="h-3.5 w-3.5" /> {tr("Publish")}</>}
                        </button>
                        <button className={btn} disabled={busy !== null} onClick={() => setDraft({ id: d.id, oldSlug: d.slug, body: bodyOf(d) })}><Pencil className="h-3.5 w-3.5" /> {tr("Edit")}</button>
                        <button className={btn} disabled={busy !== null} title={tr("A hidden copy, for this or another group")}
                          onClick={() => setDraft({ body: { ...bodyOf(d), title: tr("{title} (copy)", { title: d.title }).slice(0, 100), slug: "", isPublished: false } })}><Copy className="h-3.5 w-3.5" /> {tr("Copy")}</button>
                        <button className={`${btn} hover:!bg-red-50 hover:text-red-600`} disabled={busy !== null} aria-label={tr("Delete {title}", { title: d.title })}
                          onClick={() => {
                            if (!window.confirm(tr("Delete the demo \"{title}\"? Its link stops working for everyone who has it.", { title: d.title }))) return;
                            run(d.id, async () => { await demosService.remove(d.id); await refresh(d.slug); setDemos(await demosService.list()); });
                          }}><Trash2 className="h-3.5 w-3.5" /></button>
                      </>
                    )}
                  </div>
                </div>
              ))}
            </div>
          </section>
        );
      })}
    </div>
  );
}

/** Open a published demo and copy its link. */
export function DemoLinks({ slug, className }: { slug: string; className: string }) {
  useLang();
  const [copied, setCopied] = useState("");
  async function copy() {
    const url = tr("{origin}/demo/{slug}", { origin: window.location.origin, slug });
    try {
      await navigator.clipboard.writeText(url);
      setCopied(tr("Copied"));
      setTimeout(() => setCopied(""), 2000);
    } catch {
      window.prompt(`${tr("Copy the link")}:`, url);
    }
  }
  return (
    <>
      <a href={`/demo/${slug}`} target="_blank" rel="noreferrer" className={className}><ExternalLink className="h-3.5 w-3.5" /> {tr("Open")}</a>
      <button type="button" onClick={copy} className={className}><Link2 className="h-3.5 w-3.5" /> {copied || tr("Copy link")}</button>
    </>
  );
}
