"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { Loader2, X } from "lucide-react";
import { projectsService, apiError } from "@/services/projects.service";
import { leadsService } from "@/services/leads.service";
import { toDateInput } from "@/lib/utils";
import { CURRENCIES, PLATFORMS, PREPAYMENT, PROJECT_STATUSES } from "./constants";
import type { Lead, PrepaymentStatus, ProjectDetail, ProjectInput, ProjectStatus } from "@/types";

// Re-exported for existing imports.
export { PROJECT_STATUSES, PLATFORMS } from "./constants";

const input =
  "w-full px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";
const label = "block text-xs font-medium text-gray-700 mb-1.5";
const section = "text-[11px] font-semibold uppercase tracking-wider text-gray-400 pt-2";

interface Props {
  open: boolean;
  onClose: () => void;
  project?: ProjectDetail;
  initialLeadId?: string;
  onSaved: (project: ProjectDetail) => void;
}

type Form = Record<
  | "title" | "requirements" | "expectedResult" | "nextAction" | "platform" | "projectUrl" | "technologies"
  | "currency" | "hourlyRate" | "clientBudget" | "clientBudgetMax" | "agreedPrice" | "prepaymentAmount"
  | "plannedHours" | "responseDeadline" | "nextContactAt" | "startDate" | "dueDate" | "expectedPaymentAt" | "leadId",
  string
> & { status: ProjectStatus; prepaymentStatus: PrepaymentStatus };

const s = (v?: number | null) => (v === null || v === undefined ? "" : String(v));

function toForm(p?: ProjectDetail, leadId?: string): Form {
  return {
    title: p?.title ?? "",
    requirements: p?.requirements ?? "",
    expectedResult: p?.expectedResult ?? "",
    nextAction: p?.nextAction ?? "",
    status: p?.status ?? "Found",
    platform: p?.platform ?? "",
    projectUrl: p?.projectUrl ?? "",
    technologies: p?.technologies ?? "",
    currency: p?.currency ?? "ILS",
    hourlyRate: p?.hourlyRate ? String(p.hourlyRate) : "",
    clientBudget: s(p?.clientBudget),
    clientBudgetMax: s(p?.clientBudgetMax),
    agreedPrice: s(p?.agreedPrice),
    prepaymentStatus: p?.prepaymentStatus ?? "None",
    prepaymentAmount: s(p?.prepaymentAmount),
    plannedHours: s(p?.plannedHours),
    responseDeadline: toDateInput(p?.responseDeadline),
    nextContactAt: toDateInput(p?.nextContactAt),
    startDate: toDateInput(p?.startDate),
    dueDate: toDateInput(p?.dueDate),
    expectedPaymentAt: toDateInput(p?.expectedPaymentAt),
    leadId: p?.lead?.id ?? leadId ?? "",
  };
}

const num = (v: string) => (v.trim() === "" || isNaN(parseFloat(v)) ? null : parseFloat(v));
const str = (v: string) => (v.trim() === "" ? null : v.trim());
const date = (v: string) => (v ? `${v}T12:00:00Z` : null);

export function ProjectFormModal({ open, onClose, project, initialLeadId, onSaved }: Props) {
  const isEdit = !!project;
  const [leads, setLeads] = useState<Lead[]>([]);
  const initial = useMemo(() => toForm(project, initialLeadId), [project, initialLeadId]);
  const [form, setForm] = useState<Form>(initial);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const titleRef = useRef<HTMLInputElement>(null);
  const dirty = JSON.stringify(form) !== JSON.stringify(initial);

  useEffect(() => {
    if (open) leadsService.getAll().then(setLeads).catch(() => {});
  }, [open]);

  useEffect(() => {
    if (!open) return;
    setForm(initial);
    setError("");
    setTimeout(() => titleRef.current?.focus(), 50);
  }, [open, initial]);

  /** Never lose typed data silently. */
  function requestClose() {
    if (dirty && !confirm("Discard unsaved changes?")) return;
    onClose();
  }

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") requestClose(); };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  });

  const set = (k: keyof Form) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>) =>
    setForm((f) => ({ ...f, [k]: e.target.value }));

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!form.title.trim()) { setError("Title is required."); return; }
    setLoading(true);
    setError("");
    const payload: ProjectInput = {
      title: form.title.trim(),
      requirements: str(form.requirements),
      expectedResult: str(form.expectedResult),
      nextAction: str(form.nextAction),
      status: form.status,
      platform: str(form.platform),
      projectUrl: str(form.projectUrl),
      technologies: str(form.technologies),
      currency: form.currency,
      hourlyRate: num(form.hourlyRate),
      clientBudget: num(form.clientBudget),
      clientBudgetMax: num(form.clientBudgetMax),
      agreedPrice: num(form.agreedPrice),
      prepaymentStatus: form.prepaymentStatus,
      prepaymentAmount: num(form.prepaymentAmount),
      plannedHours: num(form.plannedHours),
      responseDeadline: date(form.responseDeadline),
      nextContactAt: date(form.nextContactAt),
      startDate: date(form.startDate),
      dueDate: date(form.dueDate),
      expectedPaymentAt: date(form.expectedPaymentAt),
      leadId: form.leadId || null,
    };
    try {
      const saved = isEdit && project
        ? await projectsService.save(project.id, payload)
        : await projectsService.create(payload);
      onSaved(saved);
      onClose();
    } catch (err) {
      // Keep the form open with everything the user typed.
      setError(apiError(err, `Failed to ${isEdit ? "update" : "create"} the card. Your input is kept — try again.`));
    } finally {
      setLoading(false);
    }
  }

  if (!open) return null;

  return (
    <div
      className="fixed inset-0 z-50 flex items-end sm:items-center justify-center sm:p-4 bg-black/40 backdrop-blur-sm"
      onClick={(e) => { if (e.target === e.currentTarget) requestClose(); }}
    >
      <div className="bg-white rounded-t-2xl sm:rounded-2xl shadow-xl w-full max-w-2xl max-h-[95vh] flex flex-col">
        <div className="flex items-center justify-between px-5 sm:px-6 py-4 border-b border-gray-100">
          <h2 className="text-sm font-semibold text-gray-900">{isEdit ? "Edit order card" : "New order from a listing"}</h2>
          <button onClick={requestClose} aria-label="Close" className="p-1.5 rounded-lg text-gray-400 hover:bg-gray-100 hover:text-gray-600 transition-colors">
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="px-5 sm:px-6 py-4 space-y-4 overflow-y-auto">
          <p className={section}>Listing</p>
          <div>
            <label className={label}>Title <span className="text-red-500">*</span></label>
            <input ref={titleRef} value={form.title} onChange={set("title")} required
              placeholder="Google Sheets → Google Calendar sync" className={input} />
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            <div>
              <label className={label}>Platform</label>
              <select value={form.platform} onChange={set("platform")} className={input}>
                <option value="">— not specified —</option>
                {PLATFORMS.map((p) => <option key={p} value={p}>{p}</option>)}
              </select>
            </div>
            <div>
              <label className={label}>Listing link</label>
              <input value={form.projectUrl} onChange={set("projectUrl")} type="url"
                placeholder="https://…" className={input} />
            </div>
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            <div>
              <label className={label}>Client / contact</label>
              <select value={form.leadId} onChange={set("leadId")} className={input}>
                <option value="">— not known yet —</option>
                {leads.map((l) => (
                  <option key={l.id} value={l.id}>{l.name}{l.company && l.company !== l.name ? ` · ${l.company}` : ""}</option>
                ))}
              </select>
            </div>
            <div>
              <label className={label}>Status</label>
              <select value={form.status} onChange={set("status")} className={input}>
                {PROJECT_STATUSES.map((st) => <option key={st.value} value={st.value}>{st.label}</option>)}
              </select>
            </div>
          </div>
          <div className="grid grid-cols-3 gap-3">
            <div>
              <label className={label}>Budget from</label>
              <input type="number" min="0" step="1" value={form.clientBudget} onChange={set("clientBudget")} placeholder="30" className={input} />
            </div>
            <div>
              <label className={label}>to</label>
              <input type="number" min="0" step="1" value={form.clientBudgetMax} onChange={set("clientBudgetMax")} placeholder="250" className={input} />
            </div>
            <div>
              <label className={label}>Currency</label>
              <select value={form.currency} onChange={set("currency")} className={input}>
                {CURRENCIES.map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
            </div>
          </div>

          <p className={section}>Scope</p>
          <div>
            <label className={label}>Requirements (brief)</label>
            <textarea value={form.requirements} onChange={set("requirements")} rows={3}
              placeholder="What the client asked for" className={`${input} resize-y`} />
          </div>
          <div>
            <label className={label}>Expected result</label>
            <textarea value={form.expectedResult} onChange={set("expectedResult")} rows={2}
              placeholder="What the client receives at the end" className={`${input} resize-y`} />
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            <div>
              <label className={label}>Next action</label>
              <input value={form.nextAction} onChange={set("nextAction")} placeholder="Ask about deleted rows" className={input} />
            </div>
            <div>
              <label className={label}>Technologies</label>
              <input value={form.technologies} onChange={set("technologies")} placeholder="Google Apps Script" className={input} />
            </div>
          </div>

          <p className={section}>Dates</p>
          <div className="grid grid-cols-2 sm:grid-cols-3 gap-3">
            <div>
              <label className={label}>Respond by</label>
              <input type="date" value={form.responseDeadline} onChange={set("responseDeadline")} className={input} />
            </div>
            <div>
              <label className={label}>Next contact</label>
              <input type="date" value={form.nextContactAt} onChange={set("nextContactAt")} className={input} />
            </div>
            <div>
              <label className={label}>Start</label>
              <input type="date" value={form.startDate} onChange={set("startDate")} className={input} />
            </div>
            <div>
              <label className={label}>Delivery deadline</label>
              <input type="date" value={form.dueDate} onChange={set("dueDate")} className={input} />
            </div>
            <div>
              <label className={label}>Expected payment</label>
              <input type="date" value={form.expectedPaymentAt} onChange={set("expectedPaymentAt")} className={input} />
            </div>
          </div>

          <p className={section}>Money &amp; hours</p>
          <div className="grid grid-cols-2 sm:grid-cols-3 gap-3">
            <div>
              <label className={label}>Agreed price</label>
              <input type="number" min="0" step="1" value={form.agreedPrice} onChange={set("agreedPrice")} placeholder="—" className={input} />
            </div>
            <div>
              <label className={label}>Hourly rate</label>
              <input type="number" min="0" step="1" value={form.hourlyRate} onChange={set("hourlyRate")} placeholder="—" className={input} />
            </div>
            <div>
              <label className={label}>Planned hours</label>
              <input type="number" min="0" step="0.5" value={form.plannedHours} onChange={set("plannedHours")}
                placeholder="or use estimate" className={input} />
            </div>
            <div className="col-span-2 sm:col-span-2">
              <label className={label}>Prepayment / reserve</label>
              <select value={form.prepaymentStatus} onChange={set("prepaymentStatus")} className={input}>
                {PREPAYMENT.map((p) => <option key={p.value} value={p.value}>{p.label}</option>)}
              </select>
            </div>
            <div>
              <label className={label}>Prepayment amount</label>
              <input type="number" min="0" step="1" value={form.prepaymentAmount} onChange={set("prepaymentAmount")} placeholder="—" className={input} />
            </div>
          </div>
          <p className="text-[11px] text-gray-400">Money actually received is recorded with “Record payment” on the card — never assumed from the agreed price.</p>

          {error && <p role="alert" className="text-xs text-red-600 bg-red-50 border border-red-100 px-3 py-2 rounded-lg">{error}</p>}

          <div className="sticky bottom-0 -mx-5 sm:-mx-6 px-5 sm:px-6 py-3 bg-white border-t border-gray-100 flex justify-end gap-2">
            <button type="button" onClick={requestClose} className="px-4 py-2 rounded-xl text-sm font-medium text-gray-600 border border-gray-200 hover:bg-gray-50 transition-colors">
              Cancel
            </button>
            <button type="submit" disabled={loading} className="flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium transition-colors disabled:opacity-60">
              {loading && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
              {isEdit ? "Save" : "Create card"}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
