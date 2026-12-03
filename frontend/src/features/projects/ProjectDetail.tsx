"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import {
  ArrowLeft, ExternalLink, Pencil, Trash2, Loader2, Lock, Unlock, CheckCircle2,
  Hammer, Phone, MessageSquare, GitPullRequestArrow, StickyNote, Plus, X,
} from "lucide-react";
import { projectsService } from "@/services/projects.service";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { useAuth } from "@/lib/auth-context";
import { formatDate, formatHours, formatMoney } from "@/lib/utils";
import { ProjectFormModal, PROJECT_STATUSES } from "./ProjectFormModal";
import type { EstimateItem, LogEntryType, ProjectDetail as Project, ProjectStatus } from "@/types";

const card = "bg-white rounded-2xl border border-gray-100 shadow-sm";
const input =
  "w-full px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";

const LOG_TYPES: Record<LogEntryType, { label: string; icon: typeof Hammer; color: string }> = {
  WorkReport:    { label: "Work report",    icon: Hammer,              color: "bg-indigo-50 text-indigo-600" },
  Meeting:       { label: "Call / meeting", icon: Phone,               color: "bg-sky-50 text-sky-600" },
  ClientMessage: { label: "Client message", icon: MessageSquare,       color: "bg-emerald-50 text-emerald-600" },
  ChangeRequest: { label: "Change request", icon: GitPullRequestArrow, color: "bg-amber-50 text-amber-600" },
  Note:          { label: "Note",           icon: StickyNote,          color: "bg-gray-100 text-gray-500" },
};

function errorText(e: unknown, fallback: string): string {
  const data = (e as { response?: { data?: unknown } })?.response?.data;
  return typeof data === "string" && data ? data : fallback;
}

export function ProjectDetail({ id }: { id: string }) {
  const router = useRouter();
  const { isManager, isAdmin } = useAuth();
  const [project, setProject] = useState<Project | null>(null);
  const [notFound, setNotFound] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    projectsService.getById(id).then(setProject).catch(() => setNotFound(true));
  }, [id]);

  async function run(action: () => Promise<Project>, fallback: string) {
    setBusy(true);
    setError("");
    try {
      setProject(await action());
      return true;
    } catch (e) {
      setError(errorText(e, fallback));
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function handleDelete() {
    if (!project || !confirm(`Delete project "${project.title}" with its estimate and journal?`)) return;
    await projectsService.delete(project.id);
    router.push("/projects");
  }

  if (notFound) {
    return (
      <div className="text-center py-16 text-gray-400">
        <p>Project not found.</p>
        <Link href="/projects" className="text-indigo-600 hover:underline text-sm mt-2 inline-block">Back to Projects</Link>
      </div>
    );
  }
  if (!project) {
    return (
      <div className="max-w-5xl mx-auto space-y-6 animate-pulse">
        <div className="h-32 bg-gray-100 rounded-2xl" />
        <div className="h-64 bg-gray-100 rounded-2xl" />
      </div>
    );
  }

  const m = project.metrics;
  const price = project.agreedPrice ?? (m.estimateTotal || null);

  return (
    <>
      <div className="max-w-5xl mx-auto space-y-6">
        <Link href="/projects" className="inline-flex items-center gap-1.5 text-sm text-gray-500 hover:text-gray-900 transition-colors">
          <ArrowLeft className="w-4 h-4" /> Back to Projects
        </Link>

        {/* Header */}
        <div className={`${card} p-6`}>
          <div className="flex flex-wrap items-start justify-between gap-4">
            <div className="min-w-0">
              <h1 className="text-xl font-bold text-gray-900">{project.title}</h1>
              <div className="flex flex-wrap items-center gap-2 mt-2 text-sm text-gray-500">
                {project.lead ? (
                  <Link href={`/leads/${project.lead.id}`} className="text-indigo-600 hover:underline">
                    {project.lead.name}{project.lead.company && project.lead.company !== project.lead.name ? ` · ${project.lead.company}` : ""}
                  </Link>
                ) : <span>No client linked</span>}
                {project.platform && (
                  <span className="text-xs text-gray-500 bg-gray-100 px-2 py-0.5 rounded-full">{project.platform}</span>
                )}
                {project.projectUrl && (
                  <a href={project.projectUrl} target="_blank" rel="noopener noreferrer"
                    className="inline-flex items-center gap-1 text-xs text-gray-500 hover:text-indigo-600">
                    <ExternalLink className="w-3.5 h-3.5" /> Project page
                  </a>
                )}
              </div>
            </div>
            <div className="flex items-center gap-2 shrink-0">
              {isManager ? (
                <select
                  value={project.status}
                  disabled={busy}
                  onChange={(e) => run(() => projectsService.update(project.id, { status: e.target.value as ProjectStatus }), "Failed to change status.")}
                  className="px-3 py-2 rounded-xl border border-gray-200 text-sm font-medium text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500"
                >
                  {PROJECT_STATUSES.map((s) => <option key={s.value} value={s.value}>{s.label}</option>)}
                </select>
              ) : <StatusBadge type="project" status={project.status} />}
              {isManager && (
                <button onClick={() => setEditOpen(true)}
                  className="flex items-center gap-1.5 px-3 py-2 rounded-xl border border-gray-200 text-sm font-medium text-gray-600 hover:bg-gray-50">
                  <Pencil className="w-3.5 h-3.5" /> Edit
                </button>
              )}
              {isAdmin && (
                <button onClick={handleDelete} title="Delete project"
                  className="p-2 rounded-xl border border-gray-200 text-gray-400 hover:text-red-600 hover:border-red-200 hover:bg-red-50">
                  <Trash2 className="w-4 h-4" />
                </button>
              )}
            </div>
          </div>

          <div className="mt-5">
            <div className="flex justify-between text-xs text-gray-500 mb-1.5">
              <span>Progress</span><span className="font-medium text-gray-700">{project.progressPercent}%</span>
            </div>
            <div className="h-2 rounded-full bg-gray-100 overflow-hidden">
              <div className="h-full bg-indigo-500 rounded-full transition-all" style={{ width: `${project.progressPercent}%` }} />
            </div>
          </div>
        </div>

        {error && (
          <div className="flex items-center justify-between text-sm text-red-700 bg-red-50 border border-red-100 px-4 py-2.5 rounded-xl">
            {error}
            <button onClick={() => setError("")}><X className="w-4 h-4" /></button>
          </div>
        )}

        {/* Metrics */}
        <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
          <Metric label="Price" value={formatMoney(price, project.currency)}
            hint={project.agreedPrice != null ? "agreed" : m.estimateTotal ? "from estimate" : project.clientBudget ? `client budget ${formatMoney(project.clientBudget, project.currency)}` : "not set"} />
          <Metric label="Estimate" value={formatHours(m.estimateHours)}
            hint={m.estimateTotal ? formatMoney(m.estimateTotal, project.currency) : "no lines yet"} />
          <Metric label="Hours spent" value={formatHours(m.loggedHours)}
            hint={m.estimateUsedPercent != null ? `${m.estimateUsedPercent}% of estimate` : undefined}
            warn={(m.estimateUsedPercent ?? 0) > 100} />
          {project.status === "Completed" ? (
            <Metric label="Real hourly rate"
              value={m.effectiveHourlyRate ? formatMoney(m.effectiveHourlyRate, project.currency) : "—"}
              hint={m.hoursVariancePercent != null ? `${m.hoursVariancePercent > 0 ? "+" : ""}${m.hoursVariancePercent}% vs estimate` : undefined}
              warn={(m.hoursVariancePercent ?? 0) > 15} />
          ) : (
            <Metric label="Change requests" value={String(m.changeRequests)}
              hint={project.dueDate ? `deadline ${formatDate(project.dueDate)}` : "no deadline"} warn={m.changeRequests > 0} />
          )}
        </div>

        <div className="grid lg:grid-cols-3 gap-6 items-start">
          <div className="lg:col-span-2 space-y-6">
            {/* Requirements */}
            <section className={`${card} p-6`}>
              <h2 className="text-sm font-semibold text-gray-900 mb-3">Client requirements</h2>
              {project.requirements
                ? <p className="text-sm text-gray-700 whitespace-pre-wrap leading-relaxed">{project.requirements}</p>
                : <p className="text-sm text-gray-400">Not recorded yet. Use Edit to write down what the client asked for.</p>}
            </section>

            <EstimateSection project={project} busy={busy} canEdit={isManager} run={run} />
            <JournalSection project={project} busy={busy} canEdit={isManager} run={run} />
          </div>

          {/* Side */}
          <div className="space-y-6">
            <section className={`${card} p-5 space-y-3 text-sm`}>
              <h2 className="text-sm font-semibold text-gray-900">Terms</h2>
              <Row k="Hourly rate" v={project.hourlyRate ? formatMoney(project.hourlyRate, project.currency) : "—"} />
              <Row k="Client budget" v={formatMoney(project.clientBudget, project.currency)} />
              <Row k="Agreed price" v={formatMoney(project.agreedPrice, project.currency)} />
              <Row k="Estimate approved" v={project.estimateApprovedAt ? formatDate(project.estimateApprovedAt) : "—"} />
              <Row k="Started" v={project.startDate ? formatDate(project.startDate) : "—"} />
              <Row k="Deadline" v={project.dueDate ? formatDate(project.dueDate) : "—"} />
              <Row k="Completed" v={project.completedAt ? formatDate(project.completedAt) : "—"} />
              <Row k="Created" v={formatDate(project.createdAt)} />
            </section>

            <RetroSection key={project.retrospective ?? ""} project={project} canEdit={isManager} run={run} />
          </div>
        </div>
      </div>

      <ProjectFormModal open={editOpen} onClose={() => setEditOpen(false)} project={project} onSaved={setProject} />
    </>
  );
}

// ── Small pieces ────────────────────────────────────────────

function Metric({ label, value, hint, warn }: { label: string; value: string; hint?: string; warn?: boolean }) {
  return (
    <div className={`${card} p-4`}>
      <p className="text-xs font-medium text-gray-500">{label}</p>
      <p className={`text-lg font-bold mt-1 ${warn ? "text-red-600" : "text-gray-900"}`}>{value}</p>
      {hint && <p className="text-[11px] text-gray-400 mt-0.5">{hint}</p>}
    </div>
  );
}

function Row({ k, v }: { k: string; v: string }) {
  return (
    <div className="flex justify-between gap-3">
      <span className="text-gray-500">{k}</span>
      <span className="text-gray-900 font-medium text-right">{v}</span>
    </div>
  );
}

type Run = (action: () => Promise<Project>, fallback: string) => Promise<boolean>;

// ── Estimate (calculation sheet) ────────────────────────────

function EstimateSection({ project, busy, canEdit, run }: { project: Project; busy: boolean; canEdit: boolean; run: Run }) {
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
      "Failed to save estimate line.");
    if (ok) { setDraft(empty); setEditing(null); }
  }

  return (
    <section className={card}>
      <div className="flex flex-wrap items-center justify-between gap-3 px-6 py-4 border-b border-gray-100">
        <div>
          <h2 className="text-sm font-semibold text-gray-900">Estimate</h2>
          <p className="text-xs text-gray-400 mt-0.5">
            {locked
              ? `Approved by the client on ${formatDate(project.estimateApprovedAt!)} — locked`
              : "Prepare before work starts, then lock it when the client approves"}
          </p>
        </div>
        {canEdit && (locked ? (
          <button disabled={busy}
            onClick={() => confirm("Reopen the approved estimate? This is recorded in the journal.") &&
              run(() => projectsService.reopenEstimate(project.id), "Failed to reopen estimate.")}
            className="flex items-center gap-1.5 px-3 py-2 rounded-xl border border-gray-200 text-xs font-medium text-gray-600 hover:bg-gray-50">
            <Unlock className="w-3.5 h-3.5" /> Reopen
          </button>
        ) : (
          <button disabled={busy || project.estimateItems.length === 0}
            onClick={() => run(() => projectsService.approveEstimate(project.id), "Failed to approve estimate.")}
            className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-medium disabled:opacity-50">
            <CheckCircle2 className="w-3.5 h-3.5" /> Client approved
          </button>
        ))}
      </div>

      <table className="w-full text-sm">
        <thead>
          <tr className="text-left text-xs text-gray-400 border-b border-gray-100">
            <th className="px-6 py-2.5 font-medium">Work item</th>
            <th className="px-3 py-2.5 font-medium text-right">Hours</th>
            <th className="px-3 py-2.5 font-medium text-right">Rate</th>
            <th className="px-3 py-2.5 font-medium text-right">Total</th>
            {editable && <th className="w-10" />}
          </tr>
        </thead>
        <tbody>
          {project.estimateItems.length === 0 && (
            <tr><td colSpan={5} className="px-6 py-6 text-center text-gray-400 text-sm">No estimate lines yet.</td></tr>
          )}
          {project.estimateItems.map((i) => (
            <tr key={i.id} onClick={() => startEdit(i)}
              className={`border-b border-gray-50 ${editable ? "cursor-pointer hover:bg-gray-50" : ""} ${editing?.id === i.id ? "bg-indigo-50/50" : ""}`}>
              <td className="px-6 py-2.5">
                <span className="text-gray-900">{i.title}</span>
                {i.description && <p className="text-xs text-gray-400">{i.description}</p>}
              </td>
              <td className="px-3 py-2.5 text-right text-gray-700">{i.hours}</td>
              <td className="px-3 py-2.5 text-right text-gray-500">{formatMoney(i.effectiveRate, project.currency)}</td>
              <td className="px-3 py-2.5 text-right font-medium text-gray-900">{formatMoney(i.total, project.currency)}</td>
              {editable && (
                <td className="pr-3 text-right">
                  <button title="Delete line"
                    onClick={(e) => { e.stopPropagation(); run(() => projectsService.deleteEstimateItem(project.id, i.id), "Failed to delete line."); }}
                    className="p-1 rounded text-gray-300 hover:text-red-600"><Trash2 className="w-3.5 h-3.5" /></button>
                </td>
              )}
            </tr>
          ))}
          {project.estimateItems.length > 0 && (
            <tr className="bg-gray-50/60">
              <td className="px-6 py-2.5 font-semibold text-gray-900">Total</td>
              <td className="px-3 py-2.5 text-right font-semibold text-gray-900">{project.metrics.estimateHours}</td>
              <td />
              <td className="px-3 py-2.5 text-right font-semibold text-gray-900">{formatMoney(project.metrics.estimateTotal, project.currency)}</td>
              {editable && <td />}
            </tr>
          )}
        </tbody>
      </table>

      {locked && (
        <p className="flex items-center gap-1.5 px-6 py-3 text-xs text-gray-400 border-t border-gray-100">
          <Lock className="w-3.5 h-3.5" /> Scope changes go to the journal as “Change request”.
        </p>
      )}

      {editable && (
        <form onSubmit={save} className="grid grid-cols-12 gap-2 px-6 py-4 border-t border-gray-100">
          <input className={`${input} col-span-12 sm:col-span-5`} placeholder="Work item, e.g. Auth & roles"
            value={draft.title} onChange={(e) => setDraft({ ...draft, title: e.target.value })} required />
          <input className={`${input} col-span-4 sm:col-span-2`} type="number" min="0" step="0.5" placeholder="Hours"
            value={draft.hours} onChange={(e) => setDraft({ ...draft, hours: e.target.value })} required />
          <input className={`${input} col-span-4 sm:col-span-2`} type="number" min="0" step="1"
            placeholder={project.hourlyRate ? `${project.hourlyRate}` : "Rate"}
            value={draft.rate} onChange={(e) => setDraft({ ...draft, rate: e.target.value })} />
          <div className="col-span-4 sm:col-span-3 flex gap-1.5">
            <button type="submit" disabled={busy}
              className="flex-1 flex items-center justify-center gap-1 px-3 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-60">
              {busy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : editing ? "Save" : <><Plus className="w-3.5 h-3.5" /> Add</>}
            </button>
            {editing && (
              <button type="button" onClick={() => { setEditing(null); setDraft(empty); }}
                className="px-2.5 rounded-xl border border-gray-200 text-gray-500 hover:bg-gray-50"><X className="w-4 h-4" /></button>
            )}
          </div>
          <input className={`${input} col-span-12`} placeholder="Details (optional)"
            value={draft.description} onChange={(e) => setDraft({ ...draft, description: e.target.value })} />
          {!project.hourlyRate && (
            <p className="col-span-12 text-xs text-amber-600">Tip: set the project hourly rate (Edit) so lines without a rate are priced.</p>
          )}
        </form>
      )}
    </section>
  );
}

// ── Journal: work reports, calls, client messages, change requests ──

function JournalSection({ project, busy, canEdit, run }: { project: Project; busy: boolean; canEdit: boolean; run: Run }) {
  const today = new Date().toISOString().split("T")[0];
  const empty = { type: "WorkReport" as LogEntryType, date: today, hours: "", progress: "", summary: "", details: "" };
  const [draft, setDraft] = useState(empty);
  const [open, setOpen] = useState(false);

  async function save(e: React.FormEvent) {
    e.preventDefault();
    if (!draft.summary.trim()) return;
    const ok = await run(() => projectsService.addLogEntry(project.id, {
      type: draft.type,
      date: draft.date ? draft.date + "T12:00:00Z" : undefined,
      summary: draft.summary.trim(),
      details: draft.details.trim() || undefined,
      hours: draft.hours ? parseFloat(draft.hours) : undefined,
      progressPercent: draft.progress ? parseInt(draft.progress, 10) : undefined,
    }), "Failed to add entry.");
    if (ok) { setDraft({ ...empty, type: draft.type }); setOpen(false); }
  }

  return (
    <section className={card}>
      <div className="flex items-center justify-between px-6 py-4 border-b border-gray-100">
        <div>
          <h2 className="text-sm font-semibold text-gray-900">Journal</h2>
          <p className="text-xs text-gray-400 mt-0.5">What was done, calls, client messages and scope changes</p>
        </div>
        {canEdit && !open && (
          <button onClick={() => setOpen(true)}
            className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-medium">
            <Plus className="w-3.5 h-3.5" /> Add entry
          </button>
        )}
      </div>

      {open && (
        <form onSubmit={save} className="px-6 py-4 border-b border-gray-100 bg-gray-50/50 space-y-2">
          <div className="grid grid-cols-2 sm:grid-cols-4 gap-2">
            <select className={input} value={draft.type} onChange={(e) => setDraft({ ...draft, type: e.target.value as LogEntryType })}>
              {Object.entries(LOG_TYPES).map(([k, v]) => <option key={k} value={k}>{v.label}</option>)}
            </select>
            <input className={input} type="date" value={draft.date} onChange={(e) => setDraft({ ...draft, date: e.target.value })} />
            <input className={input} type="number" min="0" step="0.25" placeholder="Hours"
              value={draft.hours} onChange={(e) => setDraft({ ...draft, hours: e.target.value })} />
            <input className={input} type="number" min="0" max="100" step="5" placeholder={`Progress % (${project.progressPercent})`}
              value={draft.progress} onChange={(e) => setDraft({ ...draft, progress: e.target.value })} />
          </div>
          <input className={input} placeholder="Summary — what was done / what was agreed" required
            value={draft.summary} onChange={(e) => setDraft({ ...draft, summary: e.target.value })} />
          <textarea className={`${input} resize-y`} rows={3} placeholder="Details (optional)"
            value={draft.details} onChange={(e) => setDraft({ ...draft, details: e.target.value })} />
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => { setOpen(false); setDraft(empty); }}
              className="px-3 py-2 rounded-xl text-sm text-gray-600 border border-gray-200 hover:bg-white">Cancel</button>
            <button type="submit" disabled={busy}
              className="flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-60">
              {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />} Save entry
            </button>
          </div>
        </form>
      )}

      {project.logEntries.length === 0 ? (
        <p className="px-6 py-8 text-center text-sm text-gray-400">No entries yet.</p>
      ) : (
        <ul className="divide-y divide-gray-50">
          {project.logEntries.map((e) => {
            const t = LOG_TYPES[e.type] ?? LOG_TYPES.Note;
            const Icon = t.icon;
            return (
              <li key={e.id} className="group flex gap-3 px-6 py-3.5">
                <div className={`w-8 h-8 rounded-lg flex items-center justify-center shrink-0 ${t.color}`}>
                  <Icon className="w-4 h-4" />
                </div>
                <div className="flex-1 min-w-0">
                  <div className="flex flex-wrap items-baseline gap-x-2">
                    <p className="text-sm font-medium text-gray-900">{e.summary}</p>
                    {e.hours > 0 && <span className="text-xs text-indigo-600 font-medium">{formatHours(e.hours)}</span>}
                    {e.progressPercent != null && <span className="text-xs text-gray-400">→ {e.progressPercent}%</span>}
                  </div>
                  {e.details && <p className="text-xs text-gray-500 mt-1 whitespace-pre-wrap">{e.details}</p>}
                  <p className="text-[11px] text-gray-400 mt-1">
                    {t.label} · {formatDate(e.date)}{e.createdBy ? ` · ${e.createdBy}` : ""}
                  </p>
                </div>
                {canEdit && (
                  <button title="Delete entry"
                    onClick={() => confirm("Delete this journal entry?") &&
                      run(() => projectsService.deleteLogEntry(project.id, e.id), "Failed to delete entry.")}
                    className="opacity-0 group-hover:opacity-100 p-1 h-fit rounded text-gray-300 hover:text-red-600">
                    <Trash2 className="w-3.5 h-3.5" />
                  </button>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}

// ── Retrospective: lessons to improve the service ───────────

function RetroSection({ project, canEdit, run }: { project: Project; canEdit: boolean; run: Run }) {
  const [text, setText] = useState(project.retrospective ?? "");
  const [saved, setSaved] = useState(false);
  const dirty = text !== (project.retrospective ?? "");

  async function save() {
    if (await run(() => projectsService.update(project.id, { retrospective: text }), "Failed to save notes.")) {
      setSaved(true);
      setTimeout(() => setSaved(false), 1500);
    }
  }

  return (
    <section className={`${card} p-5`}>
      <h2 className="text-sm font-semibold text-gray-900">Lessons learned</h2>
      <p className="text-xs text-gray-400 mt-0.5 mb-3">What went well, what to estimate or do differently next time</p>
      <textarea value={text} onChange={(e) => setText(e.target.value)} readOnly={!canEdit} rows={5}
        placeholder="e.g. Design revisions took 2× longer — include revision rounds in the estimate."
        className={`${input} resize-y`} />
      {canEdit && (
        <div className="flex justify-end items-center gap-2 mt-2">
          {saved && <span className="text-xs text-emerald-600">Saved</span>}
          <button onClick={save} disabled={!dirty}
            className="px-3 py-1.5 rounded-lg bg-slate-900 text-white text-xs font-medium disabled:opacity-40">Save</button>
        </div>
      )}
    </section>
  );
}

