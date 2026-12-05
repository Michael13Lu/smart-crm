"use client";

import { useEffect, useState } from "react";
import { Loader2, Pencil, Plus, Trash2, X } from "lucide-react";
import { serviceOffersService, type ProspectFinding, type SaveServiceOffer, type ServiceOffer } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { FINDING_LABEL } from "./constants";

const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";
const label = "block text-xs font-medium text-gray-600 mb-1";
const btn = "inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg";
const FINDINGS = Object.keys(FINDING_LABEL) as ProspectFinding[];
const EMPTY: SaveServiceOffer = { name: "", description: "", priceFrom: null, priceTo: null, currency: "ILS", days: null, solves: [], isActive: true };

function price(o: ServiceOffer) {
  const n = (x: number) => x.toLocaleString("en-US");
  if (o.priceFrom != null && o.priceTo != null && o.priceFrom !== o.priceTo) return `${n(o.priceFrom)}–${n(o.priceTo)} ${o.currency}`;
  if (o.priceFrom != null) return `${n(o.priceFrom)} ${o.currency}`;
  if (o.priceTo != null) return `up to ${n(o.priceTo)} ${o.currency}`;
  return "price not set";
}

/** What you sell, with price ranges. Meeting preparation offers the items that answer what the site check found. */
export function OffersManager({ canEdit, onClose }: { canEdit: boolean; onClose: () => void }) {
  const [items, setItems] = useState<ServiceOffer[] | null>(null);
  const [editing, setEditing] = useState<string | "new" | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    serviceOffersService.list().then((x) => { if (!cancelled) setItems(x); })
      .catch((e) => { if (!cancelled) setError(apiError(e, "Could not load the offers.")); });
    return () => { cancelled = true; };
  }, [reload]);

  async function run(key: string, action: () => Promise<unknown>) {
    setBusy(key);
    setError("");
    try {
      await action();
      setEditing(null);
      setReload((n) => n + 1);
    } catch (e) {
      setError(apiError(e, "Could not save."));
    } finally {
      setBusy(null);
    }
  }

  return (
    <div className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center gap-2">
        <h2 className="text-sm font-semibold text-gray-900">What I offer</h2>
        <span className="text-xs text-gray-500">Meeting preparation picks the items that answer the site check. Prices are yours to set.</span>
        <button onClick={onClose} className="ml-auto text-gray-400 hover:text-gray-700"><X className="w-4 h-4" /></button>
      </div>
      {error && <p className="text-sm text-red-700">{error}</p>}
      {items === null ? (
        <div className="flex justify-center py-4"><Loader2 className="w-5 h-5 animate-spin text-gray-400" /></div>
      ) : (
        <div className="divide-y divide-gray-50">
          {items.map((o) => editing === o.id ? (
            <OfferForm key={o.id} initial={{ ...o }} busy={busy === o.id} onCancel={() => setEditing(null)}
              onSave={(body) => run(o.id, () => serviceOffersService.update(o.id, body))} />
          ) : (
            <div key={o.id} className="py-2 flex flex-wrap items-start gap-2">
              <div className="flex-1 min-w-[240px]">
                <div className="flex flex-wrap items-center gap-2">
                  <span className={`text-sm font-medium ${o.isActive ? "text-gray-900" : "text-gray-400 line-through"}`}>{o.name}</span>
                  <span className={`text-xs ${o.priceFrom == null && o.priceTo == null ? "text-amber-700" : "text-gray-600"}`}>{price(o)}</span>
                  {o.days != null && <span className="text-xs text-gray-500">~{o.days} days</span>}
                </div>
                {o.description && <p className="text-xs text-gray-500 mt-0.5">{o.description}</p>}
                <div className="flex flex-wrap gap-1 mt-1">
                  {o.solves.map((f) => <span key={f} className="text-[11px] px-1.5 py-0.5 rounded bg-amber-50 text-amber-800">{FINDING_LABEL[f]}</span>)}
                </div>
              </div>
              {canEdit && (
                <div className="flex items-center gap-1">
                  <button onClick={() => setEditing(o.id)} className={`${btn} text-gray-600 hover:bg-gray-100`}><Pencil className="w-3.5 h-3.5" /> Edit</button>
                  <button disabled={busy !== null} onClick={() => { if (window.confirm(`Delete “${o.name}”? Old meeting notes keep their text.`)) run(o.id, () => serviceOffersService.remove(o.id)); }}
                    className={`${btn} text-gray-400 hover:text-red-600 hover:bg-red-50`}><Trash2 className="w-3.5 h-3.5" /></button>
                </div>
              )}
            </div>
          ))}
          {editing === "new" && (
            <OfferForm initial={EMPTY} busy={busy === "new"} onCancel={() => setEditing(null)}
              onSave={(body) => run("new", () => serviceOffersService.create(body))} />
          )}
        </div>
      )}
      {canEdit && editing === null && (
        <button onClick={() => setEditing("new")} className={`${btn} border border-indigo-200 text-indigo-700 hover:bg-indigo-50`}>
          <Plus className="w-3.5 h-3.5" /> Add an offer
        </button>
      )}
    </div>
  );
}

function OfferForm({ initial, busy, onSave, onCancel }: {
  initial: SaveServiceOffer; busy: boolean; onSave: (o: SaveServiceOffer) => void; onCancel: () => void;
}) {
  const [o, setO] = useState<SaveServiceOffer>(initial);
  const num = (v: string) => (v === "" ? null : Math.max(0, Number(v)));
  return (
    <form onSubmit={(e) => { e.preventDefault(); onSave(o); }} className="py-3 space-y-2">
      <div className="grid gap-2 sm:grid-cols-6">
        <div className="sm:col-span-2">
          <label className={label}>Name *</label>
          <input required className={input} value={o.name} onChange={(e) => setO({ ...o, name: e.target.value })} />
        </div>
        <div>
          <label className={label}>Price from</label>
          <input type="number" min={0} className={input} value={o.priceFrom ?? ""} onChange={(e) => setO({ ...o, priceFrom: num(e.target.value) })} />
        </div>
        <div>
          <label className={label}>Price to</label>
          <input type="number" min={0} className={input} value={o.priceTo ?? ""} onChange={(e) => setO({ ...o, priceTo: num(e.target.value) })} />
        </div>
        <div className="sm:col-span-2 grid grid-cols-2 gap-2">
          <div>
            <label className={label}>Currency</label>
            <select className={input} value={o.currency} onChange={(e) => setO({ ...o, currency: e.target.value })}>
              {["ILS", "USD", "EUR"].map((c) => <option key={c}>{c}</option>)}
            </select>
          </div>
          <div>
            <label className={label}>Days</label>
            <input type="number" min={0} className={input} value={o.days ?? ""} onChange={(e) => setO({ ...o, days: num(e.target.value) })} />
          </div>
        </div>
      </div>
      <div>
        <label className={label}>Description</label>
        <textarea rows={2} className={input} value={o.description ?? ""} onChange={(e) => setO({ ...o, description: e.target.value })} />
      </div>
      <div>
        <span className={label}>Answers these site problems</span>
        <div className="flex flex-wrap gap-x-3 gap-y-1">
          {FINDINGS.map((f) => (
            <label key={f} className="inline-flex items-center gap-1 text-xs text-gray-700">
              <input type="checkbox" checked={o.solves.includes(f)}
                onChange={(e) => setO({ ...o, solves: e.target.checked ? [...o.solves, f] : o.solves.filter((x) => x !== f) })} />
              {FINDING_LABEL[f]}
            </label>
          ))}
        </div>
      </div>
      <div className="flex items-center gap-2">
        <label className="inline-flex items-center gap-1.5 text-xs text-gray-600 mr-2">
          <input type="checkbox" checked={o.isActive} onChange={(e) => setO({ ...o, isActive: e.target.checked })} /> Offered now
        </label>
        <button type="submit" disabled={busy} className={`${btn} bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60`}>
          {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />} Save
        </button>
        <button type="button" onClick={onCancel} className={`${btn} text-gray-600 hover:bg-gray-100`}>Cancel</button>
      </div>
    </form>
  );
}
