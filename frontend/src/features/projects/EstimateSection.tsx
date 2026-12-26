"use client";

import { useState } from "react";
import { CheckCircle2, Loader2, Lock, Plus, Trash2, Unlock, X } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { projectsService } from "@/services/projects.service";
import { formatDate, formatMoney } from "@/lib/utils";
import { card, input, type Run } from "./ui";
import type { EstimateItem, ProjectDetail as Project } from "@/types";

// ── Estimate (calculation sheet) ────────────────────────────

export function EstimateSection({ project, busy, canEdit, run }: { project: Project; busy: boolean; canEdit: boolean; run: Run }) {
  useLang();
  const locked = !!project.estimateApprovedAt;
  const empty = { title: "", hours: "", rate: "", description: "" };
  const [draft, setDraft] = useState(empty);
  const [editing, setEditing] = useState<EstimateItem | null>(null);
  const editable = canEdit && !locked;

  function startEdit(item: EstimateItem) {
    if (!editable) return;
    setEditing(item);
    setDraft({ title: item.title, hours: String(item.hours), rate: item.rate != null ? String(item.rate) : "", description: item.description ?? "" });
  }

  async function save(e: React.FormEvent) {
    e.preventDefault();
    const hours = parseFloat(draft.hours);
    if (!draft.title.trim() || isNaN(hours) || hours < 0) return;
    const body = {
      title: draft.title.trim(),
      hours,
      rate: draft.rate.trim() ? parseFloat(draft.rate) : undefined,
      description: draft.description.trim() || undefined,
    };
    const ok = await run(
      () => editing
        ? projectsService.updateEstimateItem(project.id, editing.id, body)
        : projectsService.addEstimateItem(project.id, body),
      tr("Failed to save estimate line."));
    if (ok) { setDraft(empty); setEditing(null); }
  }

  return (
    <section className={card}>
      <div className="flex flex-wrap items-center justify-between gap-3 px-6 py-4 border-b border-gray-100">
        <div>
          <h2 className="text-sm font-semibold text-gray-900">{tr("Estimate")}</h2>
          <p className="text-xs text-gray-400 mt-0.5">
            {locked
              ? tr("Approved by the client on {estimateApprovedAt} — locked", { estimateApprovedAt: formatDate(project.estimateApprovedAt!) })
              : tr("Prepare before work starts, then lock it when the client approves")}
          </p>
        </div>
        {canEdit && (locked ? (
          <button disabled={busy}
            onClick={() => confirm(tr("Reopen the approved estimate? This is recorded in the journal.")) &&
              run(() => projectsService.reopenEstimate(project.id), tr("Failed to reopen estimate."))}
            className="flex items-center gap-1.5 px-3 py-2 rounded-xl border border-gray-200 text-xs font-medium text-gray-600 hover:bg-gray-50">
            <Unlock className="w-3.5 h-3.5" /> {tr("Reopen")}
          </button>
        ) : (
          <button disabled={busy || project.estimateItems.length === 0}
            onClick={() => run(() => projectsService.approveEstimate(project.id), tr("Failed to approve estimate."))}
            className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-medium disabled:opacity-50">
            <CheckCircle2 className="w-3.5 h-3.5" /> {tr("Client approved")}
          </button>
        ))}
      </div>

      <table className="w-full text-sm">
        <thead>
          <tr className="text-start text-xs text-gray-400 border-b border-gray-100">
            <th className="px-6 py-2.5 font-medium">{tr("Work item")}</th>
            <th className="px-3 py-2.5 font-medium text-end">{tr("Hours")}</th>
            <th className="px-3 py-2.5 font-medium text-end">{tr("Rate")}</th>
            <th className="px-3 py-2.5 font-medium text-end">{tr("Total")}</th>
            {editable && <th className="w-10" />}
          </tr>
        </thead>
        <tbody>
          {project.estimateItems.length === 0 && (
            <tr><td colSpan={5} className="px-6 py-6 text-center text-gray-400 text-sm">{tr("No estimate lines yet.")}</td></tr>
          )}
          {project.estimateItems.map((i) => (
            <tr key={i.id} onClick={() => startEdit(i)}
              className={`border-b border-gray-50 ${editable ? "cursor-pointer hover:bg-gray-50" : ""} ${editing?.id === i.id ? "bg-indigo-50/50" : ""}`}>
              <td className="px-6 py-2.5">
                <span className="text-gray-900">{i.title}</span>
                {i.description && <p className="text-xs text-gray-400">{i.description}</p>}
              </td>
              <td className="px-3 py-2.5 text-end text-gray-700">{i.hours}</td>
              <td className="px-3 py-2.5 text-end text-gray-500">{formatMoney(i.effectiveRate, project.currency)}</td>
              <td className="px-3 py-2.5 text-end font-medium text-gray-900">{formatMoney(i.total, project.currency)}</td>
              {editable && (
                <td className="pe-3 text-end">
                  <button title={tr("Delete line")}
                    onClick={(e) => { e.stopPropagation(); run(() => projectsService.deleteEstimateItem(project.id, i.id), tr("Failed to delete line.")); }}
                    className="p-1 rounded text-gray-300 hover:text-red-600"><Trash2 className="w-3.5 h-3.5" /></button>
                </td>
              )}
            </tr>
          ))}
          {project.estimateItems.length > 0 && (
            <tr className="bg-gray-50/60">
              <td className="px-6 py-2.5 font-semibold text-gray-900">{tr("Total")}</td>
              <td className="px-3 py-2.5 text-end font-semibold text-gray-900">{project.metrics.estimateHours}</td>
              <td />
              <td className="px-3 py-2.5 text-end font-semibold text-gray-900">{formatMoney(project.metrics.estimateTotal, project.currency)}</td>
              {editable && <td />}
            </tr>
          )}
        </tbody>
      </table>

      {locked && (
        <p className="flex items-center gap-1.5 px-6 py-3 text-xs text-gray-400 border-t border-gray-100">
          <Lock className="w-3.5 h-3.5" /> {tr("Scope changes go to the journal as “Change request”.")}
        </p>
      )}

      {editable && (
        <form onSubmit={save} className="grid grid-cols-12 gap-2 px-6 py-4 border-t border-gray-100">
          <input className={`${input} col-span-12 sm:col-span-5`} placeholder={tr("Work item, e.g. Auth & roles")}
            value={draft.title} onChange={(e) => setDraft({ ...draft, title: e.target.value })} required />
          <input className={`${input} col-span-4 sm:col-span-2`} type="number" min="0" step="0.5" placeholder={tr("Hours")}
            value={draft.hours} onChange={(e) => setDraft({ ...draft, hours: e.target.value })} required />
          <input className={`${input} col-span-4 sm:col-span-2`} type="number" min="0" step="1"
            placeholder={project.hourlyRate ? `${project.hourlyRate}` : tr("Rate")}
            value={draft.rate} onChange={(e) => setDraft({ ...draft, rate: e.target.value })} />
          <div className="col-span-4 sm:col-span-3 flex gap-1.5">
            <button type="submit" disabled={busy}
              className="flex-1 flex items-center justify-center gap-1 px-3 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-60">
              {busy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : editing ? tr("Save") : <><Plus className="w-3.5 h-3.5" /> {tr("Add")}</>}
            </button>
            {editing && (
              <button type="button" onClick={() => { setEditing(null); setDraft(empty); }}
                className="px-2.5 rounded-xl border border-gray-200 text-gray-500 hover:bg-gray-50"><X className="w-4 h-4" /></button>
            )}
          </div>
          <input className={`${input} col-span-12`} placeholder={tr("Details (optional)")}
            value={draft.description} onChange={(e) => setDraft({ ...draft, description: e.target.value })} />
          {!project.hourlyRate && (
            <p className="col-span-12 text-xs text-amber-600">{tr("Tip: set the project hourly rate (Edit) so lines without a rate are priced.")}</p>
          )}
        </form>
      )}
    </section>
  );
}
