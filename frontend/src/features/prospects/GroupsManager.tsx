"use client";

import { useState } from "react";
import { Archive, ArchiveRestore, Loader2, Pencil, Plus, Trash2, X } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { prospectGroupsService, type ProspectGroup, type SaveProspectGroup } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";

interface Props {
  groups: ProspectGroup[];
  canEdit: boolean;
  onChanged: () => void;
  onClose: () => void;
}

const EMPTY: SaveProspectGroup = { name: "", isActive: true, needsBooking: false, offerHe: "", offerRu: "", offerEn: "", typicalValue: null };

/** The user's own groups of businesses: add, edit the offer texts, archive when no longer relevant, delete. */
export function GroupsManager({ groups, canEdit, onChanged, onClose }: Props) {
  useLang();
  const [editing, setEditing] = useState<string | "new" | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState("");

  async function run(id: string, action: () => Promise<unknown>) {
    setBusy(id);
    setError("");
    try {
      await action();
      onChanged();
    } catch (e) {
      setError(apiError(e, tr("Could not update the group.")));
    } finally {
      setBusy(null);
    }
  }

  const toSave = (g: ProspectGroup): SaveProspectGroup => ({
    name: g.name, isActive: g.isActive, needsBooking: g.needsBooking, offerHe: g.offerHe, offerRu: g.offerRu, offerEn: g.offerEn, typicalValue: g.typicalValue ?? null,
  });
  const btn = "inline-flex items-center gap-1 px-2 py-1 text-xs rounded-lg disabled:opacity-60";

  return (
    <div className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center justify-between">
        <div>
          <h3 className="text-sm font-semibold text-gray-900">{tr("Business groups")}</h3>
          <p className="text-xs text-gray-500">{tr("Each group has its own offer in the messages. Archive a group that is no longer relevant — its businesses stay.")}</p>
        </div>
        <button onClick={onClose} className="p-1 text-gray-400 hover:text-gray-700" aria-label={tr("Close")}><X className="w-4 h-4" /></button>
      </div>

      {error && <p className="text-sm text-red-700">{error}</p>}

      <div className="divide-y divide-gray-100">
        {groups.map((g) => editing === g.id ? (
          <GroupForm key={g.id} initial={toSave(g)} onCancel={() => setEditing(null)}
            onSave={(body) => run(g.id, async () => { await prospectGroupsService.update(g.id, body); setEditing(null); })} />
        ) : (
          <div key={g.id} className="flex flex-wrap items-center gap-2 py-2">
            <span className={`text-sm ${g.isActive ? "text-gray-900" : "text-gray-400 line-through"}`}>{g.name}</span>
            <span className="text-xs text-gray-500">{tr("{n} business|{n} businesses", { n: g.prospectCount })}</span>
            {!g.isActive && <span className="text-xs px-2 py-0.5 rounded-full bg-gray-100 text-gray-500">{tr("Archived")}</span>}
            {g.needsBooking && <span className="text-xs px-2 py-0.5 rounded-full bg-sky-50 text-sky-700">{tr("Booking matters")}</span>}
            {g.typicalValue != null && <span className="text-xs text-gray-500" title={tr("How much such businesses can usually pay (feeds the score)")}>{tr("value {typicalValue}", { typicalValue: g.typicalValue })}</span>}
            {canEdit && (
              <div className="ms-auto flex items-center gap-1">
                {busy === g.id && <Loader2 className="w-3.5 h-3.5 animate-spin text-gray-400" />}
                <button onClick={() => setEditing(g.id)} disabled={busy !== null} className={`${btn} text-gray-600 hover:bg-gray-100`}>
                  <Pencil className="w-3.5 h-3.5" /> {tr("Edit")}
                </button>
                <button disabled={busy !== null}
                  onClick={() => run(g.id, () => prospectGroupsService.update(g.id, { ...toSave(g), isActive: !g.isActive }))}
                  className={`${btn} text-gray-600 hover:bg-gray-100`}>
                  {g.isActive ? <><Archive className="w-3.5 h-3.5" /> {tr("Archive")}</> : <><ArchiveRestore className="w-3.5 h-3.5" /> {tr("Restore")}</>}
                </button>
                <button disabled={busy !== null}
                  onClick={() => {
                    const note = g.prospectCount > 0 ? ` ${tr("Its {prospectCount} businesses will stay, without a group.", { prospectCount: g.prospectCount })}` : "";
                    if (window.confirm(tr("Delete the group \"{name}\"?{note}", { name: g.name, note }))) run(g.id, () => prospectGroupsService.remove(g.id));
                  }}
                  className={`${btn} text-gray-400 hover:text-red-600 hover:bg-red-50`} aria-label={tr("Delete {name}", { name: g.name })}>
                  <Trash2 className="w-3.5 h-3.5" />
                </button>
              </div>
            )}
          </div>
        ))}
      </div>

      {canEdit && (editing === "new" ? (
        <GroupForm initial={EMPTY} onCancel={() => setEditing(null)}
          onSave={(body) => run("new", async () => { await prospectGroupsService.create(body); setEditing(null); })} />
      ) : (
        <button onClick={() => setEditing("new")} className={`${btn} border border-dashed border-gray-300 text-gray-700 hover:bg-gray-50 px-3 py-1.5`}>
          <Plus className="w-3.5 h-3.5" /> {tr("Add group")}
        </button>
      ))}
    </div>
  );
}

function GroupForm({ initial, onSave, onCancel }: {
  initial: SaveProspectGroup;
  onSave: (g: SaveProspectGroup) => Promise<void>;
  onCancel: () => void;
}) {
  useLang();
  const [g, setG] = useState(initial);
  const [saving, setSaving] = useState(false);
  const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500";
  const label = "block text-xs font-medium text-gray-600 mb-1";

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    try { await onSave(g); } finally { setSaving(false); }
  }

  return (
    <form onSubmit={submit} className="py-3 space-y-3">
      <div className="flex flex-wrap items-end gap-3">
        <div className="flex-1 min-w-[200px]">
          <label className={label}>{tr("Group name *")}</label>
          <input required maxLength={100} className={input} value={g.name} autoFocus
            placeholder={tr("Bakeries, kindergartens, real estate…")} onChange={(e) => setG({ ...g, name: e.target.value })} />
        </div>
        <label className="flex items-center gap-2 text-sm text-gray-700 pb-2">
          <input type="checkbox" checked={g.needsBooking} onChange={(e) => setG({ ...g, needsBooking: e.target.checked })} />
          {tr("Clients book appointments (mention missing online booking)")}
        </label>
        <div className="w-40">
          <label className={label} title={tr("Your estimate of how much such businesses can pay for software. Feeds the “can pay” part of the score.")}>{tr("Typical value (0–100)")}</label>
          <input type="number" min={0} max={100} className={input} value={g.typicalValue ?? ""} placeholder="e.g. 70"
            onChange={(e) => setG({ ...g, typicalValue: e.target.value === "" ? null : Math.max(0, Math.min(100, Number(e.target.value))) })} />
        </div>
      </div>
      <p className="text-xs text-gray-500">{tr("What you offer this kind of business — one or two sentences. Empty = a general offer (websites, client management, automation).")}</p>
      <div className="grid gap-3 sm:grid-cols-3">
        <div>
          <label className={label}>{tr("Offer in Hebrew")}</label>
          <textarea rows={4} dir="rtl" maxLength={600} className={input} value={g.offerHe ?? ""} onChange={(e) => setG({ ...g, offerHe: e.target.value })} />
        </div>
        <div>
          <label className={label}>{tr("Offer in Russian")}</label>
          <textarea rows={4} maxLength={600} className={input} value={g.offerRu ?? ""} onChange={(e) => setG({ ...g, offerRu: e.target.value })} />
        </div>
        <div>
          <label className={label}>{tr("Offer in English")}</label>
          <textarea rows={4} maxLength={600} className={input} value={g.offerEn ?? ""} onChange={(e) => setG({ ...g, offerEn: e.target.value })} />
        </div>
      </div>
      <div className="flex gap-2">
        <button type="submit" disabled={saving}
          className="px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">{saving ? tr("Saving…") : tr("Save group")}</button>
        <button type="button" onClick={onCancel} className="px-4 py-2 text-sm rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
      </div>
    </form>
  );
}
