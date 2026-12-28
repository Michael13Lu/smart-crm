"use client";

import { Fragment, useEffect, useState } from "react";
import { Check, History, Loader2, Pencil, Plus, Tags, Trash2 } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { useAuth } from "@/lib/auth-context";
import { apiError } from "@/services/projects.service";
import { serviceOffersService, type SaveServiceOffer, type ServiceOffer } from "@/services/prospects.service";
import { PriceForm } from "./PriceForm";
import { PriceHistory } from "./PriceHistory";
import { byCategory, EMPTY, hasPrice, range } from "./shared";

const FILTERS = [{ key: "all", label: msg("All") }, { key: "approved", label: msg("Approved") }, { key: "draft", label: msg("Drafts") }] as const;
const icon = "rounded-lg p-2 text-gray-500 hover:bg-gray-100 disabled:opacity-50";
const DASH = <span className="text-gray-400">—</span>;

/** What the user sells, for how much and how much work it is: one table he edits himself. Assistants add drafts, he approves them. */
export function PriceListView() {
  useLang();
  const { isManager } = useAuth();
  const [items, setItems] = useState<ServiceOffer[] | null>(null);
  const [filter, setFilter] = useState<(typeof FILTERS)[number]["key"]>("all");
  const [editing, setEditing] = useState<string | null>(null);
  /** The item whose history is open; "" = of the whole list. */
  const [history, setHistory] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    serviceOffersService.list().then(setItems).catch((e) => setError(apiError(e, tr("Could not load the price list."))));
  }, []);

  async function run(action: () => Promise<unknown>) {
    setBusy(true);
    setError("");
    try {
      await action();
      setItems(await serviceOffersService.list());
      setVersion((v) => v + 1);
      setEditing(null);
    } catch (e) {
      setError(apiError(e, tr("Could not save.")));
    } finally {
      setBusy(false);
    }
  }
  const save = (id: string, body: SaveServiceOffer) => run(() => serviceOffersService.update(id, body));

  const shown = items?.filter((o) => filter === "all" || o.approved === (filter === "approved")) ?? [];
  const categories = [...new Set((items ?? []).flatMap((o) => (o.category ? [o.category] : [])))];
  const drafts = items?.filter((o) => !o.approved).length ?? 0;

  const actions = (o: ServiceOffer) => (
    <span className="flex items-center justify-end">
      {isManager && !o.approved && hasPrice(o) && (
        <button disabled={busy} onClick={() => save(o.id, { ...o, approved: true })}
          className="inline-flex items-center gap-1 rounded-lg bg-emerald-700 px-2.5 py-1.5 text-xs text-white hover:bg-emerald-800 disabled:opacity-60"><Check className="h-3.5 w-3.5" /> {tr("Approve")}</button>
      )}
      <button onClick={() => setHistory(history === o.id ? null : o.id)} aria-label={tr("History of {name}", { name: o.name })} title={tr("History")} className={icon}><History className="h-4 w-4" /></button>
      {isManager && <>
        <button disabled={busy} onClick={() => setEditing(o.id)} aria-label={tr("Edit {name}", { name: o.name })} title={tr("Edit")} className={icon}><Pencil className="h-4 w-4" /></button>
        <button disabled={busy} aria-label={tr("Delete {name}", { name: o.name })} title={tr("Delete")} className={`${icon} hover:text-red-600`}
          onClick={() => { if (window.confirm(tr("Delete “{name}”? The history keeps its last values.", { name: o.name }))) void run(() => serviceOffersService.remove(o.id)); }}><Trash2 className="h-4 w-4" /></button>
      </>}
    </span>
  );
  const form = (id: string, initial: SaveServiceOffer) => (
    <PriceForm key={id} initial={initial} categories={categories} busy={busy} onCancel={() => setEditing(null)}
      onSave={(body) => (id === "new" ? run(() => serviceOffersService.create(body)) : save(id, body))} />
  );

  return (
    <div className="space-y-4">
      <div className="space-y-1 rounded-xl border border-gray-100 bg-white p-4">
        <h2 className="inline-flex items-center gap-2 text-base font-semibold text-gray-900"><Tags className="h-5 w-5 text-indigo-500" /> {tr("Price list")}</h2>
        <p className="text-sm text-gray-600">
          {tr("Your services, prices and hours of work. Clients do not see this page. Your assistants read it and add drafts; only you approve a price, and only approved prices go into meeting notes and proposals.")}
        </p>
      </div>
      {error && <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      <div className="flex flex-wrap items-center gap-1">
        {FILTERS.map((f) => (
          <button key={f.key} onClick={() => setFilter(f.key)} aria-pressed={filter === f.key}
            className={`rounded-lg px-3 py-1.5 text-xs ${filter === f.key ? "bg-gray-900 text-surface" : "bg-white text-gray-700 hover:bg-gray-100"}`}>
            {tr(f.label)}{f.key === "draft" && drafts > 0 ? ` (${drafts})` : ""}
          </button>
        ))}
        <span className="ms-auto flex gap-1">
          <button onClick={() => setHistory(history === "" ? null : "")} aria-pressed={history === ""}
            className="inline-flex items-center gap-1 rounded-lg border border-gray-200 bg-white px-3 py-1.5 text-xs text-gray-700 hover:bg-gray-50"><History className="h-3.5 w-3.5" /> {tr("History")}</button>
          {isManager && <button onClick={() => setEditing("new")}
            className="inline-flex items-center gap-1 rounded-lg bg-indigo-600 px-3 py-1.5 text-xs text-white hover:bg-indigo-700"><Plus className="h-3.5 w-3.5" /> {tr("Add")}</button>}
        </span>
      </div>

      {history !== null && <PriceHistory key={`${history}-${version}`} offerId={history || undefined} name={items?.find((o) => o.id === history)?.name} onClose={() => setHistory(null)} />}
      {editing === "new" && form("new", EMPTY)}
      {!items && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}
      {items && shown.length === 0 && <p className="rounded-xl border border-dashed border-gray-200 p-6 text-center text-sm text-gray-500">{tr("Nothing here yet.")}</p>}

      {/* A wide screen: one table */}
      {shown.length > 0 && (
        <div className="hidden overflow-x-auto rounded-xl border border-gray-100 bg-white xl:block">
          <table className="w-full text-sm">
            <thead className="border-b border-gray-100 text-start text-xs text-gray-500">
              <tr>{[tr("Service"), tr("Hours"), tr("First clients"), tr("Usual price"), tr("Monthly"), tr("Per hour"), tr("Extra costs, terms"), tr("Status"), ""].map((h) => <th key={h} className="px-3 py-2 font-medium">{h}</th>)}</tr>
            </thead>
            <tbody>
              {byCategory(shown).map(([category, list]) => (
                <Fragment key={category}>
                  <tr><th colSpan={9} dir="auto" className="bg-gray-50 px-3 py-1.5 text-start text-xs font-semibold text-gray-700">{category || tr("No category")}</th></tr>
                  {list.map((o) => editing === o.id ? (
                    <tr key={o.id}><td colSpan={9} className="p-2">{form(o.id, o)}</td></tr>
                  ) : (
                    <tr key={o.id} className="border-b border-gray-50 align-top last:border-0">
                      <td className="min-w-56 max-w-sm px-3 py-2.5"><Title o={o} /></td>
                      <td className="whitespace-nowrap px-3 py-2.5">{range(o.hoursFrom, o.hoursTo, "h") ?? DASH}</td>
                      <td className="whitespace-nowrap px-3 py-2.5 font-medium">{range(o.firstPrice, o.firstPrice, o.currency) ?? DASH}</td>
                      <td className="whitespace-nowrap px-3 py-2.5 font-medium">{range(o.priceFrom, o.priceTo, o.currency) ?? DASH}</td>
                      <td className="whitespace-nowrap px-3 py-2.5">{range(o.monthlyFrom, o.monthlyTo, o.currency) ?? DASH}</td>
                      <td className="whitespace-nowrap px-3 py-2.5">{range(o.hourlyRate, o.hourlyRate, o.currency) ?? DASH}</td>
                      <td className="max-w-60 whitespace-pre-line break-words px-3 py-2.5 text-xs text-gray-600" dir="auto">{[o.extras, o.terms].filter(Boolean).join("\n") || DASH}</td>
                      <td className="px-3 py-2.5"><Status o={o} /></td>
                      <td className="px-1 py-1.5">{actions(o)}</td>
                    </tr>
                  ))}
                </Fragment>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {/* A phone or a narrow window: a card for each */}
      <div className="space-y-4 xl:hidden">
        {byCategory(shown).map(([category, list]) => (
          <section key={category} className="space-y-2">
            <h3 dir="auto" className="text-xs font-semibold text-gray-700">{category || tr("No category")}</h3>
            {list.map((o) => editing === o.id ? <div key={o.id}>{form(o.id, o)}</div> : (
              <div key={o.id} className="space-y-2 rounded-xl border border-gray-100 bg-white p-3 text-sm">
                <div className="flex items-start gap-2"><div className="min-w-0 flex-1"><Title o={o} /></div><Status o={o} /></div>
                <dl className="grid grid-cols-2 gap-x-3 gap-y-1.5 sm:grid-cols-5">
                  {[[tr("First clients"), range(o.firstPrice, o.firstPrice, o.currency)], [tr("Usual price"), range(o.priceFrom, o.priceTo, o.currency)], [tr("Monthly"), range(o.monthlyFrom, o.monthlyTo, o.currency)],
                    [tr("Per hour"), range(o.hourlyRate, o.hourlyRate, o.currency)], [tr("Hours"), range(o.hoursFrom, o.hoursTo, "h")]].filter(([, v]) => v).map(([k, v]) => (
                    <div key={k}><dt className="text-xs text-gray-500">{k}</dt><dd className="font-medium text-gray-900">{v}</dd></div>
                  ))}
                </dl>
                {(o.extras || o.terms) && <p dir="auto" className="whitespace-pre-line break-words text-xs text-gray-600">{[o.extras, o.terms].filter(Boolean).join("\n")}</p>}
                {actions(o)}
              </div>
            ))}
          </section>
        ))}
      </div>
    </div>
  );
}

function Title({ o }: { o: ServiceOffer }) {
  return (
    <div dir="auto" className="break-words">
      <span className={`font-medium ${o.isActive ? "text-gray-900" : "text-gray-500 line-through"}`}>{o.name}</span>
      {o.description && <p className="mt-0.5 whitespace-pre-line text-xs text-gray-600">{o.description}</p>}
    </div>
  );
}

function Status({ o }: { o: ServiceOffer }) {
  useLang();
  return o.approved
    ? <span className="shrink-0 rounded-full bg-emerald-50 px-2 py-0.5 text-xs font-medium text-emerald-800">{tr("Approved")}</span>
    : <span className="shrink-0 rounded-full bg-amber-100 px-2 py-0.5 text-xs font-medium text-amber-900">{tr("Draft")}</span>;
}
