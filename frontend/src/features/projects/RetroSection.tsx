"use client";

import { useState } from "react";
import { tr, useLang } from "@/lib/i18n";
import { projectsService } from "@/services/projects.service";
import { card, input, type Run } from "./ui";
import type { ProjectDetail as Project } from "@/types";

/** Lessons learned — to estimate and serve the next client better. Remount with key={retrospective} to reset. */
export function RetroSection({ project, canEdit, run }: { project: Project; canEdit: boolean; run: Run }) {
  useLang();
  const [text, setText] = useState(project.retrospective ?? "");
  const [saved, setSaved] = useState(false);
  const dirty = text !== (project.retrospective ?? "");

  async function save() {
    if (await run(() => projectsService.updateNotes(project.id, { retrospective: text }), tr("Failed to save notes. Your text is kept."))) {
      setSaved(true);
      setTimeout(() => setSaved(false), 1500);
    }
  }

  return (
    <section className={`${card} p-5`}>
      <h2 className="text-sm font-semibold text-gray-900">{tr("Lessons learned")}</h2>
      <p className="text-xs text-gray-400 mt-0.5 mb-3">{tr("What went well, what to estimate or do differently next time")}</p>
      <textarea value={text} onChange={(e) => setText(e.target.value)} readOnly={!canEdit} rows={5}
        placeholder={tr("e.g. Design revisions took 2× longer — include revision rounds in the estimate.")}
        className={`${input} resize-y`} />
      {canEdit && (
        <div className="flex justify-end items-center gap-2 mt-2">
          {dirty && <span className="text-xs text-amber-600">{tr("Unsaved")}</span>}
          {saved && <span className="text-xs text-emerald-600">{tr("Saved")}</span>}
          <button onClick={save} disabled={!dirty}
            className="px-3 py-1.5 rounded-lg bg-gray-900 text-surface text-xs font-medium disabled:opacity-40">{tr("Save")}</button>
        </div>
      )}
    </section>
  );
}
