"use client";

import { useCallback, useEffect, useState } from "react";
import { Bot, Check, ChevronDown, ChevronRight, ListChecks, Loader2, Plus, Trash2 } from "lucide-react";
import { locale, tr, useLang } from "@/lib/i18n";
import { prospectsService, prospectTraitsService, type BusinessTrait, type Prospect, type ProspectGroup } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { pointsText } from "./PointsFields";
import { TraitForm } from "./TraitsManager";

interface Props {
  prospect: Prospect;
  groups: ProspectGroup[];
  canEdit: boolean;
  /** On the business's own page the block starts open. */
  defaultOpen?: boolean;
  /** The score changed with a characteristic that gives points. */
  onChanged: (p: Prospect) => void;
}

/**
 * What one business has for each of the user's characteristics: yes / no / not checked, a number, a text or an option.
 * Folded on the list ("Characteristics 3/8"); a manager marks them and may add one just for this business.
 */
export function BusinessTraits({ prospect: p, groups, canEdit, defaultOpen, onChanged }: Props) {
  useLang();
  const [open, setOpen] = useState(!!defaultOpen);
  const [traits, setTraits] = useState<BusinessTrait[] | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(() => {
    prospectTraitsService.forBusiness(p.id).then(setTraits).catch((e) => setError(apiError(e, tr("Could not load the characteristics."))));
  }, [p.id]);

  // Load when opened, and again when the business changes (another group means other characteristics)
  useEffect(() => { if (open) load(); }, [open, load, p.groupId]);

  const total = traits?.length ?? p.traitsTotal ?? 0;
  const done = traits ? traits.filter((t) => t.value !== null).length : p.traitsChecked ?? 0;
  const toConfirm = traits?.filter((t) => t.value !== null && t.byAssistant).length ?? 0;
  if (!open && total === 0 && !defaultOpen) return null;

  async function set(t: BusinessTrait, value: string | null, confirm = false) {
    if (!confirm && (value ?? "") === (t.value ?? "")) return;
    setBusy(t.traitId);
    setError("");
    try {
      setTraits(await prospectTraitsService.set(p.id, t.traitId, value));
      if (t.weight) onChanged(await prospectsService.get(p.id));
    } catch (e) {
      setError(apiError(e, tr("Could not save.")));
    } finally {
      setBusy(null);
    }
  }

  async function removeOwn(t: BusinessTrait) {
    if (!window.confirm(tr("Delete \"{name}\" from this business?", { name: t.name }))) return;
    setBusy(t.traitId);
    try {
      await prospectTraitsService.remove(t.traitId);
      load();
      if (t.weight) onChanged(await prospectsService.get(p.id));
    } catch (e) {
      setError(apiError(e, tr("Could not delete.")));
    } finally {
      setBusy(null);
    }
  }

  const seg = (active: boolean, tone: string) =>
    `px-2 py-0.5 text-xs rounded-md border ${active ? tone : "border-gray-200 text-gray-500 hover:bg-gray-50"} disabled:opacity-60`;
  const field = "px-2 py-1 text-xs border border-gray-200 rounded-md focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:bg-gray-50";

  return (
    <div className="mt-3 border-t border-gray-100 pt-2">
      <button onClick={() => setOpen((v) => !v)} className="inline-flex items-center gap-1.5 text-xs font-medium text-gray-600 hover:text-indigo-700">
        {open ? <ChevronDown className="w-3.5 h-3.5" /> : <ChevronRight className="rtl:-scale-x-100 w-3.5 h-3.5" />}
        <ListChecks className="w-3.5 h-3.5" /> {tr("Characteristics")}
        {total > 0 && (
          <span className={`px-1.5 rounded-full ${done === total ? "bg-emerald-50 text-emerald-700" : "bg-gray-100 text-gray-600"}`}
            title={tr("Checked of all its characteristics")}>{done}/{total}</span>
        )}
        {toConfirm > 0 && (
          <span className="inline-flex items-center gap-0.5 px-1.5 rounded-full bg-sky-50 text-sky-700" title={tr("Marked by an AI assistant, not confirmed yet")}>
            <Bot className="w-3 h-3" />{toConfirm}
          </span>
        )}
      </button>

      {open && (
        <div className="mt-2 space-y-1.5">
          {error && <p className="text-xs text-red-700">{error}</p>}
          {traits === null && !error && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}
          {traits?.length === 0 && (
            <p className="text-xs text-gray-500">{tr("No characteristics yet: add them under “Characteristics” above the list, or one just for this business.")}</p>
          )}
          {traits?.map((t) => (
            <div key={t.traitId} className="flex flex-wrap items-center gap-2"
              title={t.updatedAt ? tr("Marked by {updatedBy} on {x}{x2}", { updatedBy: t.updatedBy || "someone", x: new Date(t.updatedAt).toLocaleDateString(locale()), x2: t.source ? tr(". Seen: {source}", { source: t.source }) : "" }) : tr("Not checked yet")}>
              <span className="text-sm text-gray-800 min-w-[140px]">{t.name}</span>
              {!!t.weight && (
                <span className={`text-[11px] px-1.5 rounded-full ${t.points ? "bg-amber-100 text-amber-900 font-medium" : "bg-gray-50 text-gray-400"}`}
                  title={t.points == null ? tr("Not checked: no points yet") : t.points ? tr("They need this") : tr("They do not need this: no points")}>
                  {t.points == null ? pointsText(t.weight, t.pointsFor) : `+${t.points}`}
                </span>
              )}
              {t.scope === "business" && <span className="text-[11px] text-gray-400">{tr("only this business")}</span>}
              {t.kind === "yes_no" ? (
                <span className="inline-flex gap-1">
                  <button disabled={!canEdit || busy !== null} onClick={() => set(t, "yes")} className={seg(t.value === "yes", "border-emerald-300 bg-emerald-50 text-emerald-700")}>{tr("Yes")}</button>
                  <button disabled={!canEdit || busy !== null} onClick={() => set(t, "no")} className={seg(t.value === "no", "border-red-300 bg-red-50 text-red-700")}>{tr("No")}</button>
                  <button disabled={!canEdit || busy !== null} onClick={() => set(t, null)} className={seg(t.value === null, "border-gray-300 bg-gray-100 text-gray-700")}>{tr("Not checked")}</button>
                </span>
              ) : t.kind === "choice" ? (
                <select disabled={!canEdit || busy !== null} value={t.value ?? ""} onChange={(e) => set(t, e.target.value || null)} className={field}>
                  <option value="">{tr("Not checked")}</option>
                  {t.options.map((o) => <option key={o} value={o}>{o}</option>)}
                </select>
              ) : (
                <FreeValue key={`${t.traitId}:${t.value}`} trait={t} disabled={!canEdit || busy !== null} className={field} onSave={(v) => set(t, v)} />
              )}
              {t.value !== null && t.byAssistant && (
                <span className="inline-flex items-center gap-1 text-[11px] text-sky-700 max-w-full">
                  <Bot className="w-3 h-3 shrink-0" />
                  <span className="truncate max-w-[260px]">{t.updatedBy}{t.source ? `: ${t.source}` : ""}</span>
                  {canEdit && (
                    <button onClick={() => set(t, t.value, true)} disabled={busy !== null}
                      className="inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded border border-sky-200 hover:bg-sky-50 disabled:opacity-60"
                      title={tr("It is right: make it yours")}>
                      <Check className="w-3 h-3" /> {tr("Confirm")}
                    </button>
                  )}
                </span>
              )}
              {busy === t.traitId && <Loader2 className="w-3.5 h-3.5 animate-spin text-gray-400" />}
              {canEdit && t.scope === "business" && (
                <button onClick={() => removeOwn(t)} disabled={busy !== null} className="p-1 text-gray-300 hover:text-red-600" aria-label={tr("Delete {name}", { name: t.name })}>
                  <Trash2 className="w-3.5 h-3.5" />
                </button>
              )}
            </div>
          ))}
          {canEdit && traits !== null && (adding ? (
            <TraitForm groups={groups} forBusiness initial={{ name: "", kind: "yes_no", options: [] }} onCancel={() => setAdding(false)}
              onSave={async (body) => {
                setError("");
                try {
                  await prospectTraitsService.create({ ...body, prospectId: p.id, groupId: null });
                  setAdding(false);
                  load();
                  if (body.weight) onChanged(await prospectsService.get(p.id));
                } catch (e) {
                  setError(apiError(e, tr("Could not add the characteristic.")));
                }
              }} />
          ) : (
            <button onClick={() => setAdding(true)} className="inline-flex items-center gap-1 text-xs text-gray-500 hover:text-indigo-700">
              <Plus className="w-3.5 h-3.5" /> {tr("Just for this business")}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

/** A number or a text: saved on Enter or when leaving the field; emptied = not checked. */
function FreeValue({ trait, disabled, className, onSave }: {
  trait: BusinessTrait; disabled: boolean; className: string; onSave: (v: string | null) => void;
}) {
  useLang();
  const [text, setText] = useState(trait.value ?? "");
  return (
    <input value={text} disabled={disabled} inputMode={trait.kind === "number" ? "decimal" : undefined} maxLength={500}
      placeholder={tr("Not checked")} className={`${className} ${trait.kind === "number" ? "w-24" : "w-56"}`}
      onChange={(e) => setText(e.target.value)}
      onBlur={() => onSave(text.trim() || null)}
      onKeyDown={(e) => { if (e.key === "Enter") (e.target as HTMLInputElement).blur(); }} />
  );
}
