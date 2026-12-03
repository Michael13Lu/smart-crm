"use client";

import { useEffect, useRef, useState } from "react";
import { Loader2, X } from "lucide-react";
import { projectsService } from "@/services/projects.service";
import { leadsService } from "@/services/leads.service";
import { toDateInput } from "@/lib/utils";
import type { Lead, ProjectDetail, ProjectStatus } from "@/types";

export const PROJECT_STATUSES: { value: ProjectStatus; label: string }[] = [
  { value: "Bid", label: "Bid sent" },
  { value: "Estimating", label: "Estimating" },
  { value: "Approved", label: "Approved" },
  { value: "InProgress", label: "In progress" },
  { value: "Review", label: "Client review" },
  { value: "Completed", label: "Completed" },
  { value: "Cancelled", label: "Cancelled" },
];

export const PLATFORMS = ["XPlace", "Upwork", "Freelancer", "LinkedIn", "Referral", "Direct", "Other"];

const input =
  "w-full px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";
const label = "block text-xs font-medium text-gray-700 mb-1.5";

interface Props {
  open: boolean;
  onClose: () => void;
  project?: ProjectDetail;
  initialLeadId?: string;
  onSaved: (project: ProjectDetail) => void;
}

function num(v: string): number | undefined {
  if (v.trim() === "") return undefined;
  const n = parseFloat(v);
  return isNaN(n) ? undefined : n;
}

export function ProjectFormModal({ open, onClose, project, initialLeadId, onSaved }: Props) {
  const isEdit = !!project;
  const [leads, setLeads] = useState<Lead[]>([]);
  const [form, setForm] = useState({
    title: "", requirements: "", status: "Bid" as ProjectStatus, platform: "", projectUrl: "",
    currency: "ILS", hourlyRate: "", clientBudget: "", agreedPrice: "", startDate: "", dueDate: "", leadId: "",
  });
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const titleRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (open) leadsService.getAll().then(setLeads).catch(() => {});
  }, [open]);

  useEffect(() => {
    if (!open) return;
    setForm(project ? {
      title: project.title,
      requirements: project.requirements ?? "",
      status: project.status,
      platform: project.platform ?? "",
      projectUrl: project.projectUrl ?? "",
      currency: project.currency,
      hourlyRate: project.hourlyRate ? String(project.hourlyRate) : "",
      clientBudget: project.clientBudget != null ? String(project.clientBudget) : "",
      agreedPrice: project.agreedPrice != null ? String(project.agreedPrice) : "",
      startDate: toDateInput(project.startDate),
      dueDate: toDateInput(project.dueDate),
      leadId: project.lead?.id ?? "",
    } : {
      title: "", requirements: "", status: "Bid", platform: "", projectUrl: "", currency: "ILS",
      hourlyRate: "", clientBudget: "", agreedPrice: "", startDate: "", dueDate: "", leadId: initialLeadId ?? "",
    });
    setError("");
    setTimeout(() => titleRef.current?.focus(), 50);
  }, [open, project, initialLeadId]);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") onClose(); };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [open, onClose]);

  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>) =>
    setForm((f) => ({ ...f, [k]: e.target.value }));

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!form.title.trim()) { setError("Title is required."); return; }
    setLoading(true);
    setError("");
    const payload = {
      title: form.title.trim(),
      requirements: form.requirements,
      status: form.status,
      platform: form.platform,
      projectUrl: form.projectUrl.trim(),
      currency: form.currency,
      hourlyRate: num(form.hourlyRate),
      clientBudget: num(form.clientBudget),
      agreedPrice: num(form.agreedPrice),
      startDate: form.startDate ? form.startDate + "T00:00:00Z" : undefined,
      dueDate: form.dueDate ? form.dueDate + "T00:00:00Z" : undefined,
      leadId: form.leadId || undefined,
    };
    try {
      const saved = isEdit && project
        ? await projectsService.update(project.id, payload)
        : await projectsService.create(payload);
      onSaved(saved);
      onClose();
    } catch {
      setError(`Failed to ${isEdit ? "update" : "create"} project. Please try again.`);
    } finally {
      setLoading(false);
    }
  }

  if (!open) return null;

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/40 backdrop-blur-sm"
      onClick={(e) => { if (e.target === e.currentTarget) onClose(); }}
    >
      <div className="bg-white rounded-2xl shadow-xl w-full max-w-2xl max-h-[92vh] flex flex-col">
        <div className="flex items-center justify-between px-6 py-4 border-b border-gray-100">
          <h2 className="text-sm font-semibold text-gray-900">{isEdit ? "Edit Project" : "New Project"}</h2>
          <button onClick={onClose} className="p-1.5 rounded-lg text-gray-400 hover:bg-gray-100 hover:text-gray-600 transition-colors">
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="px-6 py-5 space-y-4 overflow-y-auto">
          <div>
            <label className={label}>Title <span className="text-red-500">*</span></label>
            <input ref={titleRef} value={form.title} onChange={set("title")} required
              placeholder="Marketplace for day tours (Next.js)" className={input} />
          </div>

          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className={label}>Client</label>
              <select value={form.leadId} onChange={set("leadId")} className={input}>
                <option value="">— No client —</option>
                {leads.map((l) => (
                  <option key={l.id} value={l.id}>{l.name}{l.company && l.company !== l.name ? ` · ${l.company}` : ""}</option>
                ))}
              </select>
            </div>
            <div>
              <label className={label}>Status</label>
              <select value={form.status} onChange={set("status")} className={input}>
                {PROJECT_STATUSES.map((s) => <option key={s.value} value={s.value}>{s.label}</option>)}
              </select>
            </div>
          </div>

          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className={label}>Platform / source</label>
              <select value={form.platform} onChange={set("platform")} className={input}>
                <option value="">—</option>
                {PLATFORMS.map((p) => <option key={p} value={p}>{p}</option>)}
              </select>
            </div>
            <div>
              <label className={label}>Project link</label>
              <input value={form.projectUrl} onChange={set("projectUrl")} type="url"
                placeholder="https://www.xplace.com/il/project/…" className={input} />
            </div>
          </div>

          <div>
            <label className={label}>Client requirements (brief)</label>
            <textarea value={form.requirements} onChange={set("requirements")} rows={4}
              placeholder="What the client asked for: features, constraints, deadlines…"
              className={`${input} resize-y`} />
          </div>

          <div className="grid grid-cols-4 gap-4">
            <div>
              <label className={label}>Currency</label>
              <select value={form.currency} onChange={set("currency")} className={input}>
                {["ILS", "USD", "EUR"].map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
            </div>
            <div>
              <label className={label}>Hourly rate</label>
              <input type="number" min="0" step="1" value={form.hourlyRate} onChange={set("hourlyRate")} placeholder="220" className={input} />
            </div>
            <div>
              <label className={label}>Client budget</label>
              <input type="number" min="0" step="1" value={form.clientBudget} onChange={set("clientBudget")} placeholder="10000" className={input} />
            </div>
            <div>
              <label className={label}>Agreed price</label>
              <input type="number" min="0" step="1" value={form.agreedPrice} onChange={set("agreedPrice")} placeholder="auto" className={input} />
            </div>
          </div>

          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className={label}>Start date</label>
              <input type="date" value={form.startDate} onChange={set("startDate")} className={input} />
            </div>
            <div>
              <label className={label}>Deadline</label>
              <input type="date" value={form.dueDate} onChange={set("dueDate")} className={input} />
            </div>
          </div>

          {error && <p className="text-xs text-red-600 bg-red-50 border border-red-100 px-3 py-2 rounded-lg">{error}</p>}

          <div className="flex justify-end gap-2 pt-1">
            <button type="button" onClick={onClose} className="px-4 py-2 rounded-xl text-sm font-medium text-gray-600 border border-gray-200 hover:bg-gray-50 transition-colors">
              Cancel
            </button>
            <button type="submit" disabled={loading} className="flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium transition-colors disabled:opacity-60">
              {loading && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
              {isEdit ? "Save Changes" : "Create Project"}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
