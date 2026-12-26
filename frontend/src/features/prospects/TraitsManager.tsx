"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Lightbulb, Loader2, Pencil, Plus, Trash2, X } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import {
  prospectTraitsService, TRAIT_KIND_LABEL, type ProspectGroup, type ProspectTrait, type SaveProspectTrait, type TraitKind,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { cleanPoints, PointsFields, pointsText } from "./PointsFields";

interface Props {
  groups: ProspectGroup[];
  canEdit: boolean;
  /** After a characteristic is added, changed or deleted: the cards and the filter reload. */
  onChanged: () => void;
  onClose: () => void;
}

const KINDS = Object.keys(TRAIT_KIND_LABEL) as TraitKind[];

/**
 * The user's own characteristics of businesses ("Parking", "Works on Saturday", "Staff"): for all businesses or for one group.
 * What each business has is marked on its card. A business's own one-off characteristics are added on its card.
 */
export function TraitsManager({ groups, canEdit, onChanged, onClose }: Props) {
  useLang();
  const [traits, setTraits] = useState<ProspectTrait[] | null>(null);
  const [editing, setEditing] = useState<string | "new" | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    prospectTraitsService.list().then(setTraits).catch((e) => setError(apiError(e, tr("Could not load the characteristics."))));
  }, []);

  async function run(id: string, action: () => Promise<unknown>) {
    setBusy(id);
    setError("");
    try {
      await action();
      setTraits(await prospectTraitsService.list());
      setEditing(null);
      onChanged();
    } catch (e) {
      setError(apiError(e, tr("Could not save the characteristic.")));
    } finally {
      setBusy(null);
    }
  }

  // For all businesses first, then group by group
  const sections: { key: string; title: string; items: ProspectTrait[] }[] = [];
  for (const t of traits ?? []) {
    const key = t.groupId ?? "all";
    let s = sections.find((x) => x.key === key);
    if (!s) sections.push(s = { key, title: t.groupName ? tr("Group: {groupName}", { groupName: t.groupName }) : tr("For all businesses"), items: [] });
    s.items.push(t);
  }
  const btn = "inline-flex items-center gap-1 px-2 py-1 text-xs rounded-lg disabled:opacity-60";

  return (
    <div className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <div>
          <h3 className="text-sm font-semibold text-gray-900">{tr("Characteristics")}</h3>
          <p className="text-xs text-gray-500">
            {tr("Your own ways to describe businesses: parking, Saturday hours, staff… Mark what each business has on its card; filter the list by them above. Unknown stays “not checked”, which is not “no”. Points show who needs you most: they count into the score.")}
          </p>
        </div>
        <div className="flex items-center gap-1 shrink-0">
          <Link href="/prospects/brainstorm" title={tr("Think together with a model which characteristics matter for one kind of business; you accept them")}
            className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border border-amber-200 bg-amber-50 text-amber-900 hover:bg-amber-100">
            <Lightbulb className="w-3.5 h-3.5" /> {tr("Brainstorm")}
          </Link>
          <button onClick={onClose} className="p-1 text-gray-400 hover:text-gray-700" aria-label={tr("Close")}><X className="w-4 h-4" /></button>
        </div>
      </div>

      {error && <p className="text-sm text-red-700">{error}</p>}
      {traits === null && !error && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}
      {traits?.length === 0 && <p className="text-sm text-gray-500">{tr("No characteristics yet.")}</p>}

      {sections.map((s) => (
        <div key={s.key}>
          <div className="flex items-center gap-2">
            <p className="text-xs font-medium text-gray-500 uppercase tracking-wide">{s.title}</p>
            <Link href={`/prospects/brainstorm/${s.key}`} className="text-xs text-amber-700 hover:underline">{tr("brainstorm")}</Link>
          </div>
          <div className="divide-y divide-gray-100">
            {s.items.map((t) => editing === t.id ? (
              <TraitForm key={t.id} groups={groups} initial={{ name: t.name, kind: t.kind, options: t.options, groupId: t.groupId, weight: t.weight, pointsFor: t.pointsFor }} fixedScope
                onCancel={() => setEditing(null)} onSave={(body) => run(t.id, () => prospectTraitsService.update(t.id, body))} />
            ) : (
              <div key={t.id} className="flex flex-wrap items-center gap-2 py-2">
                <span className="text-sm text-gray-900">{t.name}</span>
                <span className="text-xs px-2 py-0.5 rounded-full bg-gray-100 text-gray-600">{tr(TRAIT_KIND_LABEL[t.kind])}</span>
                {t.kind === "choice" && <span className="text-xs text-gray-500">{t.options.join(" · ")}</span>}
                {t.weight > 0 && <span className="text-xs px-2 py-0.5 rounded-full bg-amber-50 text-amber-800" title={tr("Points to the need of a business")}>{pointsText(t.weight, t.pointsFor)}</span>}
                <span className="text-xs text-gray-500" title={tr("Businesses checked for it, of those that have it")}>
                  {tr("checked {checked} of {applies}", { checked: t.checked, applies: t.applies })}
                </span>
                {canEdit && (
                  <div className="ms-auto flex items-center gap-1">
                    {busy === t.id && <Loader2 className="w-3.5 h-3.5 animate-spin text-gray-400" />}
                    <button onClick={() => setEditing(t.id)} disabled={busy !== null} className={`${btn} text-gray-600 hover:bg-gray-100`}>
                      <Pencil className="w-3.5 h-3.5" /> {tr("Edit")}
                    </button>
                    <button disabled={busy !== null}
                      onClick={() => {
                        const note = t.checked > 0 ? ` ${tr("What {n} business has for it is deleted too.|What {n} businesses have for it is deleted too.", { n: t.checked })}` : "";
                        if (window.confirm(tr("Delete the characteristic \"{name}\"?{note}", { name: t.name, note }))) run(t.id, () => prospectTraitsService.remove(t.id));
                      }}
                      className={`${btn} text-gray-400 hover:text-red-600 hover:bg-red-50`} aria-label={tr("Delete {name}", { name: t.name })}>
                      <Trash2 className="w-3.5 h-3.5" />
                    </button>
                  </div>
                )}
              </div>
            ))}
          </div>
        </div>
      ))}

      {canEdit && (editing === "new" ? (
        <TraitForm groups={groups} initial={{ name: "", kind: "yes_no", options: [] }}
          onCancel={() => setEditing(null)} onSave={(body) => run("new", () => prospectTraitsService.create(body))} />
      ) : (
        <button onClick={() => setEditing("new")} className={`${btn} border border-dashed border-gray-300 text-gray-700 hover:bg-gray-50 px-3 py-1.5`}>
          <Plus className="w-3.5 h-3.5" /> {tr("Add characteristic")}
        </button>
      ))}
    </div>
  );
}

/** Name, kind, options of a choice and who has it. Used here and on a card (for one business only). */
export function TraitForm({ groups, initial, fixedScope, forBusiness, onSave, onCancel }: {
  groups: ProspectGroup[];
  initial: SaveProspectTrait;
  /** Editing: who has it cannot change. */
  fixedScope?: boolean;
  /** Adding to one business: no "for whom" choice. */
  forBusiness?: boolean;
  onSave: (t: SaveProspectTrait) => Promise<void>;
  onCancel: () => void;
}) {
  useLang();
  const [t, setT] = useState(initial);
  const [optionsText, setOptionsText] = useState((initial.options ?? []).join("\n"));
  const [points, setPoints] = useState({ weight: initial.weight ?? 0, pointsFor: initial.pointsFor ?? [] });
  const [saving, setSaving] = useState(false);
  const options = t.kind === "choice" ? optionsText.split("\n").map((o) => o.trim()).filter(Boolean) : [];
  const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500";
  const label = "block text-xs font-medium text-gray-600 mb-1";

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    try {
      await onSave({ ...t, options, ...cleanPoints(t.kind, options, points) });
    } finally {
      setSaving(false);
    }
  }

  return (
    <form onSubmit={submit} className="py-3 space-y-3">
      <div className="flex flex-wrap items-end gap-3">
        <div className="flex-1 min-w-[180px]">
          <label className={label}>{tr("Name *")}</label>
          <input required maxLength={100} className={input} value={t.name} autoFocus
            placeholder={tr("Parking, Works on Saturday, Staff…")} onChange={(e) => setT({ ...t, name: e.target.value })} />
        </div>
        <div className="w-36">
          <label className={label}>{tr("Kind")}</label>
          <select className={input} value={t.kind} onChange={(e) => setT({ ...t, kind: e.target.value as TraitKind })}>
            {KINDS.map((k) => <option key={k} value={k}>{tr(TRAIT_KIND_LABEL[k])}</option>)}
          </select>
        </div>
        {!forBusiness && (
          <div className="w-52">
            <label className={label}>{tr("For")}</label>
            <select className={input} value={t.groupId ?? ""} disabled={fixedScope} title={fixedScope ? tr("Who has it cannot change: add a new one instead") : undefined}
              onChange={(e) => setT({ ...t, groupId: e.target.value || null })}>
              <option value="">{tr("All businesses")}</option>
              {groups.filter((g) => g.isActive || g.id === t.groupId).map((g) => <option key={g.id} value={g.id}>{tr("Group: {name}", { name: g.name })}</option>)}
            </select>
          </div>
        )}
      </div>
      {t.kind === "choice" && (
        <div>
          <label className={label}>{tr("Options, one per line (at least two)")}</label>
          <textarea rows={4} className={input} value={optionsText} placeholder={tr("Modern\nClassic\nOld-fashioned")}
            onChange={(e) => setOptionsText(e.target.value)} />
        </div>
      )}
      <PointsFields kind={t.kind} options={options} value={points} onChange={setPoints} />
      <div className="flex gap-2">
        <button type="submit" disabled={saving}
          className="px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">{saving ? tr("Saving…") : tr("Save")}</button>
        <button type="button" onClick={onCancel} className="px-4 py-2 text-sm rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
      </div>
    </form>
  );
}
