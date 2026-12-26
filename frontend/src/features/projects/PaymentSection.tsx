"use client";

import { useState } from "react";
import { Banknote, Loader2, Plus } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { projectsService } from "@/services/projects.service";
import { formatDate, formatMoney } from "@/lib/utils";
import { NA, PREPAYMENT } from "./constants";
import { card, input, type Run } from "./ui";
import type { ProjectDetail as Project } from "@/types";

/** Money: agreed price, prepayment, what was actually received. Nothing is invented — amounts come only from recorded payments. */
export function PaymentSection({ project, busy, canEdit, run }: { project: Project; busy: boolean; canEdit: boolean; run: Run }) {
  useLang();
  const today = new Date().toISOString().split("T")[0];
  const empty = { amount: "", date: today, note: "", isPrepayment: false, isFinal: false };
  const [draft, setDraft] = useState(empty);
  const [open, setOpen] = useState(false);

  const cur = project.currency;
  const paid = project.paidAmount ?? 0;
  const remaining = project.agreedPrice != null ? Math.max(project.agreedPrice - paid, 0) : null;
  const prepay = tr(PREPAYMENT.find((p) => p.value === project.prepaymentStatus)?.label ?? project.prepaymentStatus);
  const canPay = !["Paid", "Lost"].includes(project.status);

  async function save(e: React.FormEvent) {
    e.preventDefault();
    const amount = parseFloat(draft.amount);
    if (isNaN(amount) || amount <= 0) return;
    const ok = await run(() => projectsService.addPayment(project.id, {
      amount,
      date: draft.date ? draft.date + "T12:00:00Z" : undefined,
      note: draft.note.trim() || undefined,
      isPrepayment: draft.isPrepayment,
      isFinal: draft.isFinal,
    }), tr("Failed to record the payment. Your input is kept."));
    if (ok) { setDraft(empty); setOpen(false); }
  }

  return (
    <section className={`${card} p-5 text-sm`}>
      <div className="flex items-center justify-between mb-3">
        <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900">
          <Banknote className="w-4 h-4 text-emerald-600" /> {tr("Payment")}
        </h2>
        {canEdit && canPay && !open && (
          <button onClick={() => setOpen(true)}
            className="flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-medium">
            <Plus className="w-3.5 h-3.5" /> {tr("Record payment")}
          </button>
        )}
      </div>

      <div className="space-y-2">
        <Row k={tr("Agreed price")} v={project.agreedPrice != null ? formatMoney(project.agreedPrice, cur) : tr(NA)} />
        <Row k={tr("Prepayment")} v={`${prepay}${project.prepaymentAmount != null ? ` · ${formatMoney(project.prepaymentAmount, cur)}` : ""}`} />
        <Row k={tr("Received")} v={formatMoney(paid, cur)} strong />
        <Row k={tr("Remaining")} v={remaining != null ? formatMoney(remaining, cur) : tr(NA)} warn={!!remaining && project.status === "Delivered"} />
        <Row k={tr("Payment expected")} v={project.expectedPaymentAt ? formatDate(project.expectedPaymentAt) : tr(NA)} />
        <Row k={tr("Paid on")} v={project.paidAt ? formatDate(project.paidAt) : tr(NA)} />
      </div>

      {project.agreedPrice != null && project.agreedPrice > 0 && (
        <div className="h-1.5 rounded-full bg-gray-100 overflow-hidden mt-3">
          <div className="h-full bg-emerald-500" style={{ width: `${Math.min((paid / project.agreedPrice) * 100, 100)}%` }} />
        </div>
      )}

      {open && (
        <form onSubmit={save} className="mt-4 pt-4 border-t border-gray-100 space-y-2">
          <div className="grid grid-cols-2 gap-2">
            <input className={input} type="number" min="0.01" step="0.01" required autoFocus
              placeholder={remaining ? tr("Amount ({remaining})", { remaining }) : tr("Amount, {cur}", { cur })}
              value={draft.amount} onChange={(e) => setDraft({ ...draft, amount: e.target.value })} />
            <input className={input} type="date" value={draft.date} onChange={(e) => setDraft({ ...draft, date: e.target.value })} />
          </div>
          <input className={input} placeholder={tr("Note (e.g. bank transfer, invoice #12)")}
            value={draft.note} onChange={(e) => setDraft({ ...draft, note: e.target.value })} />
          <label className="flex items-center gap-2 text-xs text-gray-600">
            <input type="checkbox" checked={draft.isPrepayment}
              onChange={(e) => setDraft({ ...draft, isPrepayment: e.target.checked, isFinal: e.target.checked ? false : draft.isFinal })} />
            {tr("This is the prepayment")}
          </label>
          <label className="flex items-center gap-2 text-xs text-gray-600">
            <input type="checkbox" checked={draft.isFinal} disabled={draft.isPrepayment}
              onChange={(e) => setDraft({ ...draft, isFinal: e.target.checked })} />
            {tr("Final payment — mark the order as paid even if it is less than the agreed price")}
          </label>
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => { if (!draft.amount || confirm(tr("Discard this payment?"))) { setOpen(false); setDraft(empty); } }}
              className="px-3 py-1.5 rounded-lg text-xs text-gray-600 border border-gray-200">{tr("Cancel")}</button>
            <button type="submit" disabled={busy}
              className="flex items-center gap-1 px-3 py-1.5 rounded-lg bg-emerald-600 text-white text-xs font-medium disabled:opacity-60">
              {busy && <Loader2 className="w-3 h-3 animate-spin" />} {tr("Save payment")}
            </button>
          </div>
        </form>
      )}
    </section>
  );
}

function Row({ k, v, strong, warn }: { k: string; v: string; strong?: boolean; warn?: boolean }) {
  return (
    <div className="flex justify-between gap-3">
      <span className="text-gray-500">{k}</span>
      <span className={`text-end ${warn ? "text-red-600 font-semibold" : strong ? "text-gray-900 font-semibold" : v === tr(NA) ? "text-gray-400" : "text-gray-900 font-medium"}`}>{v}</span>
    </div>
  );
}
