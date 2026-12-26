"use client";

import { useState } from "react";
import { ExternalLink, KeyRound, Link2, Plus, ShieldAlert, Trash2 } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { projectsService } from "@/services/projects.service";
import { RESOURCE_KINDS } from "./constants";
import { card, input, type Run } from "./ui";
import type { ProjectDetail as Project, ResourceKind } from "@/types";

/** Links for the order (repo, docs, staging, delivery). Secrets are never stored — only where they are kept. */
export function ResourcesSection({ project, busy, canEdit, run }: { project: Project; busy: boolean; canEdit: boolean; run: Run }) {
  useLang();
  const empty = { kind: "Repository" as ResourceKind, title: "", url: "", note: "" };
  const [draft, setDraft] = useState(empty);
  const [open, setOpen] = useState(false);
  const isSecretKind = draft.kind === "Credentials";

  async function save(e: React.FormEvent) {
    e.preventDefault();
    if (!draft.title.trim()) return;
    const ok = await run(() => projectsService.addResource(project.id, {
      kind: draft.kind,
      title: draft.title.trim(),
      url: draft.url.trim() || undefined,
      note: draft.note.trim() || undefined,
    }), tr("Failed to save the link. Your input is kept."));
    if (ok) { setDraft(empty); setOpen(false); }
  }

  const label = (k: ResourceKind) => tr(RESOURCE_KINDS.find((x) => x.value === k)?.label ?? k);

  return (
    <section className={`${card} p-5 text-sm`}>
      <div className="flex items-center justify-between mb-3">
        <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900">
          <Link2 className="w-4 h-4 text-indigo-500" /> {tr("Links & access")}
        </h2>
        {canEdit && !open && (
          <button onClick={() => setOpen(true)} title={tr("Add link")}
            className="p-1.5 rounded-lg border border-gray-200 text-gray-500 hover:bg-gray-50"><Plus className="w-3.5 h-3.5" /></button>
        )}
      </div>

      {project.resources.length === 0 && !open && <p className="text-xs text-gray-400">{tr("No links yet.")}</p>}
      <ul className="space-y-2">
        {project.resources.map((r) => (
          <li key={r.id} className="group flex items-start gap-2">
            {r.kind === "Credentials"
              ? <KeyRound className="w-3.5 h-3.5 mt-0.5 text-amber-500 shrink-0" />
              : <Link2 className="w-3.5 h-3.5 mt-0.5 text-gray-400 shrink-0" />}
            <div className="flex-1 min-w-0">
              {r.url ? (
                <a href={r.url} target="_blank" rel="noopener noreferrer"
                  className="inline-flex items-center gap-1 text-indigo-600 hover:underline break-all">
                  {r.title} <ExternalLink className="w-3 h-3 shrink-0" />
                </a>
              ) : <span className="text-gray-900">{r.title}</span>}
              <p className="text-[11px] text-gray-400">{label(r.kind)}{r.note ? ` · ${r.note}` : ""}</p>
            </div>
            {canEdit && (
              <button title={tr("Remove link")} disabled={busy}
                onClick={() => confirm(tr("Remove \"{title}\"?", { title: r.title })) && run(() => projectsService.deleteResource(project.id, r.id), tr("Failed to remove the link."))}
                className="sm:opacity-0 sm:group-hover:opacity-100 p-1 rounded text-gray-300 hover:text-red-600"><Trash2 className="w-3.5 h-3.5" /></button>
            )}
          </li>
        ))}
      </ul>

      {open && (
        <form onSubmit={save} className="mt-3 pt-3 border-t border-gray-100 space-y-2">
          <select className={input} value={draft.kind} onChange={(e) => setDraft({ ...draft, kind: e.target.value as ResourceKind })}>
            {RESOURCE_KINDS.map((k) => <option key={k.value} value={k.value}>{tr(k.label)}</option>)}
          </select>
          <input className={input} required placeholder={isSecretKind ? tr("e.g. Staging admin login") : tr("Title, e.g. GitHub repo")}
            value={draft.title} onChange={(e) => setDraft({ ...draft, title: e.target.value })} />
          {!isSecretKind && (
            <input className={input} type="url" placeholder="https://…"
              value={draft.url} onChange={(e) => setDraft({ ...draft, url: e.target.value })} />
          )}
          <input className={input} placeholder={isSecretKind ? tr("Where it is kept, e.g. Bitwarden → Client X → Staging") : tr("Note (optional)")}
            value={draft.note} onChange={(e) => setDraft({ ...draft, note: e.target.value })} />
          <p className="flex items-start gap-1.5 text-[11px] text-amber-700">
            <ShieldAlert className="w-3.5 h-3.5 shrink-0 mt-px" />
            {tr("Never paste passwords, tokens or keys here — only where they are stored.")}
          </p>
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => { setOpen(false); setDraft(empty); }}
              className="px-3 py-1.5 rounded-lg text-xs text-gray-600 border border-gray-200">{tr("Cancel")}</button>
            <button type="submit" disabled={busy}
              className="px-3 py-1.5 rounded-lg bg-indigo-600 text-white text-xs font-medium disabled:opacity-60">{tr("Save")}</button>
          </div>
        </form>
      )}
    </section>
  );
}
