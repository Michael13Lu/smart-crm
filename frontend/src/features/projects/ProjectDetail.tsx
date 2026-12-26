"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import {
  AlertTriangle, ArrowLeft, Bell, BellOff, CalendarClock, Check, ExternalLink, Pencil, Target, Trash2, X,
} from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import { apiError, projectsService, remindersService } from "@/services/projects.service";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { useAuth } from "@/lib/auth-context";
import { useTimer } from "@/components/layout/timer-context";
import { ProjectTimerButton } from "@/components/layout/TimerControl";
import { formatDate, formatHours, formatMoney, toDateInput } from "@/lib/utils";
import { ProjectFormModal } from "./ProjectFormModal";
import { NA, PROJECT_STATUSES, REMINDER_LABELS } from "./constants";
import { budgetText } from "./ProjectsList";
import { card, input } from "./ui";
import { EstimateSection } from "./EstimateSection";
import { JournalSection } from "./JournalSection";
import { QuestionsSection } from "./QuestionsSection";
import { PaymentSection } from "./PaymentSection";
import { ResourcesSection } from "./ResourcesSection";
import { RetroSection } from "./RetroSection";
import { TasksSection } from "./TasksSection";
import { OutreachHistory } from "@/features/prospects/OutreachHistory";
import type { ProjectDetail as Project, ProjectStatus } from "@/types";

export function ProjectDetail({ id }: { id: string }) {
  useLang();
  const router = useRouter();
  const { isManager } = useAuth();
  const [project, setProject] = useState<Project | null>(null);
  const [notFound, setNotFound] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const { lastLogged } = useTimer();

  useEffect(() => {
    projectsService.getById(id).then(setProject).catch(() => setNotFound(true));
  }, [id]);

  // The timer wrote hours into this order's journal (from here or the header): show them.
  useEffect(() => {
    if (lastLogged?.logged && lastLogged.projectId === id)
      projectsService.getById(id).then(setProject).catch(() => { /* keep the current view */ });
  }, [lastLogged, id]);

  async function run(action: () => Promise<Project>, fallback: string) {
    setBusy(true);
    setError("");
    try {
      setProject(await action());
      return true;
    } catch (e) {
      setError(apiError(e, fallback));
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function handleDelete() {
    if (!project || !confirm(tr("Delete order \"{title}\" with its estimate, questions and history? This cannot be undone.", { title: project.title }))) return;
    try {
      await projectsService.delete(project.id);
      router.push("/projects");
    } catch (e) {
      setError(apiError(e, tr("Failed to delete the order.")));
    }
  }

  if (notFound) {
    return (
      <div className="text-center py-16 text-gray-400">
        <p>{tr("Order not found.")}</p>
        <Link href="/projects" className="text-indigo-600 hover:underline text-sm mt-2 inline-block">{tr("Back to orders")}</Link>
      </div>
    );
  }
  if (!project) {
    return (
      <div className="max-w-6xl mx-auto space-y-6 animate-pulse">
        <div className="h-32 bg-gray-100 rounded-2xl" />
        <div className="h-64 bg-gray-100 rounded-2xl" />
      </div>
    );
  }

  const m = project.metrics;
  const cur = project.currency;
  const done = project.status === "Delivered" || project.status === "Paid";

  return (
    <>
      <div className="max-w-6xl mx-auto space-y-4 sm:space-y-6">
        <Link href="/projects" className="inline-flex items-center gap-1.5 text-sm text-gray-500 hover:text-gray-900 transition-colors">
          <ArrowLeft className="rtl:-scale-x-100 w-4 h-4" /> {tr("Back to orders")}
        </Link>

        {/* Header */}
        <div className={`${card} p-4 sm:p-6`}>
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0">
              <h1 className="text-lg sm:text-xl font-bold text-gray-900 break-words">{project.title}</h1>
              <div className="flex flex-wrap items-center gap-2 mt-2 text-sm text-gray-500">
                {project.lead ? (
                  <Link href={`/leads/${project.lead.id}`} className="text-indigo-600 hover:underline">
                    {project.lead.name}{project.lead.company && project.lead.company !== project.lead.name ? ` · ${project.lead.company}` : ""}
                  </Link>
                ) : <span className="text-gray-400">{tr("Client {na}", { na: tr(NA) })}</span>}
                {project.platform && <span className="text-xs bg-gray-100 px-2 py-0.5 rounded-full">{tr(project.platform)}</span>}
                <span className="text-xs text-gray-500">{tr("Budget: {project}", { project: budgetText(project) })}</span>
                {project.projectUrl && (
                  <a href={project.projectUrl} target="_blank" rel="noopener noreferrer"
                    className="inline-flex items-center gap-1 text-xs hover:text-indigo-600">
                    <ExternalLink className="w-3.5 h-3.5" /> {tr("Listing")}
                  </a>
                )}
              </div>
            </div>
            <div className="flex items-center gap-2 w-full sm:w-auto min-w-0">
              {isManager ? (
                <select value={project.status} disabled={busy} aria-label={tr("Status")}
                  onChange={(e) => run(() => projectsService.setStatus(project.id, e.target.value as ProjectStatus), tr("Failed to change status."))}
                  className="flex-1 min-w-0 w-0 sm:w-auto sm:flex-none px-3 py-2 rounded-xl border border-gray-200 text-sm font-medium text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500">
                  {PROJECT_STATUSES.map((s) => <option key={s.value} value={s.value}>{tr(s.label)}</option>)}
                </select>
              ) : <StatusBadge type="project" status={project.status} />}
              {isManager && <ProjectTimerButton projectId={project.id} />}
              {isManager && (
                <button onClick={() => setEditOpen(true)}
                  className="flex items-center gap-1.5 px-3 py-2 rounded-xl border border-gray-200 text-sm font-medium text-gray-600 hover:bg-gray-50">
                  <Pencil className="w-3.5 h-3.5" /> {tr("Edit")}
                </button>
              )}
              {isManager && (
                <button onClick={handleDelete} title={tr("Delete order")}
                  className="p-2 rounded-xl border border-gray-200 text-gray-400 hover:text-red-600 hover:border-red-200 hover:bg-red-50">
                  <Trash2 className="w-4 h-4" />
                </button>
              )}
            </div>
          </div>

          <NextActionBar key={`${project.nextAction ?? ""}|${project.nextContactAt ?? ""}`} project={project} canEdit={isManager} busy={busy}
            save={(nextAction, nextContact) => run(() => projectsService.updateNotes(project.id, {
              nextAction,
              nextContactAt: nextContact ? nextContact + "T09:00:00Z" : undefined,
              clearNextContact: !nextContact,
            }), tr("Failed to save the next action. Your text is kept."))} />

          <div className="mt-4">
            <div className="flex justify-between text-xs text-gray-500 mb-1.5">
              <span>{tr("Progress")}</span><span className="font-medium text-gray-700">{project.progressPercent}%</span>
            </div>
            <div className="h-2 rounded-full bg-gray-100 overflow-hidden">
              <div className="h-full bg-indigo-500 rounded-full transition-all" style={{ width: `${project.progressPercent}%` }} />
            </div>
          </div>
        </div>

        {error && (
          <div role="alert" className="sticky top-0 z-20 flex items-start justify-between gap-3 text-sm text-red-700 bg-red-50 border border-red-200 shadow-sm px-4 py-2.5 rounded-xl">
            {error}
            <button onClick={() => setError("")} aria-label={tr("Dismiss")}><X className="w-4 h-4" /></button>
          </div>
        )}

        {project.missingToStart.length > 0 && (
          <div className="flex items-start gap-2 text-sm text-amber-800 bg-amber-50 border border-amber-100 px-4 py-3 rounded-xl">
            <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
            <p><span className="font-medium">{tr("Not ready to start — missing:")}</span> {project.missingToStart.map((m) => trServer(m)).join(", ")}.</p>
          </div>
        )}

        <RemindersStrip project={project} busy={busy}
          markRead={(rid) => run(async () => { await remindersService.markRead(rid); return projectsService.getById(project.id); },
            tr("Failed to mark the reminder as read."))} />

        {/* Metrics */}
        <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 sm:gap-4">
          <Metric label={tr("Planned hours")} value={formatHours(m.estimateHours)}
            hint={m.estimateTotal ? tr("estimate {estimateTotal}", { estimateTotal: formatMoney(m.estimateTotal, cur) }) : project.plannedHours ? tr("rough plan") : tr("no estimate yet")} />
          <Metric label={tr("Actual hours")} value={formatHours(m.loggedHours)}
            hint={m.estimateUsedPercent != null ? tr("{estimateUsedPercent}% of plan", { estimateUsedPercent: m.estimateUsedPercent }) : undefined}
            warn={(m.estimateUsedPercent ?? 0) > 100} />
          <Metric label={tr("Received")} value={formatMoney(project.paidAmount ?? 0, cur)}
            hint={project.agreedPrice != null ? tr("of {agreedPrice} agreed", { agreedPrice: formatMoney(project.agreedPrice, cur) }) : tr("price {na}", { na: tr(NA) })} />
          {done ? (
            <Metric label={tr("Real hourly rate")}
              value={m.effectiveHourlyRate ? formatMoney(m.effectiveHourlyRate, cur) : "—"}
              hint={m.hoursVariancePercent != null ? tr("{x}{hoursVariancePercent}% vs plan", { x: m.hoursVariancePercent > 0 ? "+" : "", hoursVariancePercent: m.hoursVariancePercent }) : undefined}
              warn={(m.hoursVariancePercent ?? 0) > 15} />
          ) : (
            <Metric label={tr("Open questions")} value={String(m.openQuestions)}
              hint={m.changeRequests ? tr("{changeRequests} change request(s)", { changeRequests: m.changeRequests }) : undefined} warn={m.openQuestions > 0} />
          )}
        </div>

        <div className="grid lg:grid-cols-3 gap-4 sm:gap-6 items-start">
          <div className="lg:col-span-2 space-y-4 sm:space-y-6 min-w-0">
            {project.lead && <OutreachHistory leadId={project.lead.id} />}
            <section className={`${card} p-4 sm:p-6 space-y-4`}>
              <Block title={tr("What the client needs")} text={project.requirements} />
              <Block title={tr("Expected result (what we deliver)")} text={project.expectedResult} />
              {project.technologies && <Block title={tr("Technologies")} text={project.technologies} />}
            </section>

            <QuestionsSection project={project} busy={busy} canEdit={isManager} run={run} />
            <div className="overflow-x-auto rounded-2xl"><EstimateSection project={project} busy={busy} canEdit={isManager} run={run} /></div>
            <JournalSection project={project} busy={busy} canEdit={isManager} run={run} />
          </div>

          <div className="space-y-4 sm:space-y-6 min-w-0">
            <PaymentSection project={project} busy={busy} canEdit={isManager} run={run} />
            <section className={`${card} p-5 space-y-2 text-sm`}>
              <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900 mb-1">
                <CalendarClock className="w-4 h-4 text-gray-400" /> {tr("Dates")}
              </h2>
              <DateRow k={tr("Reply to listing by")} v={project.responseDeadline} />
              <DateRow k={tr("Bid sent")} v={project.bidSentAt} />
              <DateRow k={tr("Next contact")} v={project.nextContactAt} />
              <DateRow k={tr("Estimate approved")} v={project.estimateApprovedAt} />
              <DateRow k={tr("Work started")} v={project.startDate} />
              <DateRow k={tr("Delivery deadline")} v={project.dueDate} />
              <DateRow k={tr("Delivered")} v={project.deliveredAt} />
              <DateRow k={tr("Closed")} v={project.completedAt} />
              <DateRow k={tr("Created")} v={project.createdAt} />
            </section>
            <TasksSection projectId={project.id} canEdit={isManager}
              closed={project.status === "Paid" || project.status === "Lost"} />
            <ResourcesSection project={project} busy={busy} canEdit={isManager} run={run} />
            <RetroSection key={project.retrospective ?? ""} project={project} canEdit={isManager} run={run} />
          </div>
        </div>
      </div>

      <ProjectFormModal open={editOpen} onClose={() => setEditOpen(false)} project={project} onSaved={setProject} />
    </>
  );
}

// ── Next action ─────────────────────────────────────────────

function NextActionBar({ project, canEdit, busy, save }: {
  project: Project; canEdit: boolean; busy: boolean;
  save: (nextAction: string, nextContact: string) => Promise<boolean>;
}) {
  useLang();
  const [editing, setEditing] = useState(false);
  const [text, setText] = useState(project.nextAction ?? "");
  const [date, setDate] = useState(toDateInput(project.nextContactAt));
  const dirty = text !== (project.nextAction ?? "") || date !== toDateInput(project.nextContactAt);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    if (await save(text.trim(), date)) setEditing(false);
  }

  if (editing) {
    return (
      <form onSubmit={submit} className="mt-4 flex flex-col sm:flex-row gap-2">
        <input autoFocus className={input} placeholder={tr("Next action, e.g. Send the proposal with 2 options")}
          value={text} onChange={(e) => setText(e.target.value)} />
        <input className={`${input} sm:w-44`} type="date" title={tr("Next contact date")} value={date} onChange={(e) => setDate(e.target.value)} />
        <div className="flex gap-2">
          <button type="submit" disabled={busy} className="flex-1 px-3 py-2 rounded-xl bg-indigo-600 text-white text-sm font-medium disabled:opacity-60">
            <Check className="w-4 h-4 mx-auto" />
          </button>
          <button type="button" onClick={() => {
            if (dirty && !confirm(tr("Discard changes?"))) return;
            setText(project.nextAction ?? ""); setDate(toDateInput(project.nextContactAt)); setEditing(false);
          }}
            className="px-3 py-2 rounded-xl border border-gray-200 text-gray-500"><X className="w-4 h-4" /></button>
        </div>
      </form>
    );
  }

  return (
    <button type="button" disabled={!canEdit} onClick={() => setEditing(true)}
      className="mt-4 w-full flex items-start gap-2 text-start px-3 py-2.5 rounded-xl bg-indigo-50/60 border border-indigo-100 hover:border-indigo-200 disabled:cursor-default">
      <Target className="w-4 h-4 text-indigo-600 shrink-0 mt-0.5" />
      <span className="flex-1 text-sm">
        <span className="text-xs font-medium text-indigo-700 block">{tr("Next action")}</span>
        <span className={project.nextAction ? "text-gray-900" : "text-gray-400"}>{project.nextAction || tr(NA)}</span>
      </span>
      {project.nextContactAt && (
        <span className="text-xs text-indigo-700 shrink-0">{tr("contact {nextContactAt}", { nextContactAt: formatDate(project.nextContactAt) })}</span>
      )}
    </button>
  );
}

// ── Reminders for this order ────────────────────────────────

function RemindersStrip({ project, busy, markRead }: { project: Project; busy: boolean; markRead: (id: string) => void }) {
  useLang();
  if (project.reminders.length === 0) return null;
  return (
    <div className="flex flex-wrap gap-2">
      {project.reminders.map((r) => {
        const tone = r.status === "Read"
          ? "bg-gray-50 border-gray-100 text-gray-400"
          : r.isOverdue ? "bg-red-50 border-red-100 text-red-700"
          : r.isDue ? "bg-amber-50 border-amber-100 text-amber-800"
          : "bg-white border-gray-100 text-gray-600";
        const state = r.status === "Read" ? tr("read") : r.isOverdue ? tr("overdue") : r.isDue ? tr("today") : tr("scheduled");
        return (
          <div key={r.id} className={`flex items-center gap-2 text-xs px-3 py-1.5 rounded-xl border ${tone}`}>
            {r.status === "Read" ? <BellOff className="w-3.5 h-3.5" /> : <Bell className="w-3.5 h-3.5" />}
            <span><span className="font-medium">{tr(REMINDER_LABELS[r.kind])}</span> · {formatDate(r.dueAt)} · {state}</span>
            {r.status !== "Read" && r.isDue && (
              <button disabled={busy} onClick={() => markRead(r.id)} title={tr("Mark as read")}
                className="ms-1 underline underline-offset-2 hover:no-underline">{tr("Got it")}</button>
            )}
          </div>
        );
      })}
    </div>
  );
}

// ── Small pieces ────────────────────────────────────────────

function Metric({ label, value, hint, warn }: { label: string; value: string; hint?: string; warn?: boolean }) {
  return (
    <div className={`${card} p-3 sm:p-4`}>
      <p className="text-xs font-medium text-gray-500">{label}</p>
      <p className={`text-base sm:text-lg font-bold mt-1 ${warn ? "text-red-600" : "text-gray-900"}`}>{value}</p>
      {hint && <p className="text-[11px] text-gray-400 mt-0.5">{hint}</p>}
    </div>
  );
}

function Block({ title, text }: { title: string; text?: string | null }) {
  return (
    <div>
      <h2 className="text-sm font-semibold text-gray-900 mb-1.5">{title}</h2>
      {text
        ? <p className="text-sm text-gray-700 whitespace-pre-wrap leading-relaxed">{text}</p>
        : <p className="text-sm text-gray-400">{tr(NA)}</p>}
    </div>
  );
}

function DateRow({ k, v }: { k: string; v?: string | null }) {
  return (
    <div className="flex justify-between gap-3">
      <span className="text-gray-500">{k}</span>
      <span className={v ? "text-gray-900 font-medium" : "text-gray-400"}>{v ? formatDate(v) : tr(NA)}</span>
    </div>
  );
}
