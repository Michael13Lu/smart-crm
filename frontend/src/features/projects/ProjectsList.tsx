"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Briefcase, Plus, Target, Timer, Wallet, Gauge } from "lucide-react";
import { projectsService } from "@/services/projects.service";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { useAuth } from "@/lib/auth-context";
import { formatDate, formatHours, formatMoney } from "@/lib/utils";
import { ProjectFormModal, PROJECT_STATUSES } from "./ProjectFormModal";
import type { ProjectInsights, ProjectSummary } from "@/types";

function Stat({ icon: Icon, label, value, hint }: {
  icon: typeof Briefcase; label: string; value: string; hint?: string;
}) {
  return (
    <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-4">
      <div className="flex items-center gap-2 text-xs font-medium text-gray-500">
        <Icon className="w-4 h-4 text-indigo-500" />
        {label}
      </div>
      <p className="text-xl font-bold text-gray-900 mt-2">{value}</p>
      {hint && <p className="text-[11px] text-gray-400 mt-0.5">{hint}</p>}
    </div>
  );
}

function pct(v?: number | null, signed = false) {
  if (v === null || v === undefined) return "—";
  return `${signed && v > 0 ? "+" : ""}${v}%`;
}

export function ProjectsList() {
  const router = useRouter();
  const { isManager } = useAuth();
  const [projects, setProjects] = useState<ProjectSummary[] | null>(null);
  const [insights, setInsights] = useState<ProjectInsights | null>(null);
  const [filter, setFilter] = useState<string>("active");
  const [createOpen, setCreateOpen] = useState(false);

  useEffect(() => {
    projectsService.getAll().then(setProjects).catch(() => setProjects([]));
    projectsService.getInsights().then(setInsights).catch(() => {});
  }, []);

  const visible = useMemo(() => {
    if (!projects) return [];
    if (filter === "all") return projects;
    if (filter === "active")
      return projects.filter((p) => !["Completed", "Cancelled"].includes(p.status));
    return projects.filter((p) => p.status === filter);
  }, [projects, filter]);

  return (
    <div className="space-y-6">
      {/* Insights: how well we estimate and sell */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
        <Stat icon={Target} label="Win rate"
          value={pct(insights?.winRatePercent)}
          hint={insights ? `${insights.bidsWon} won · ${insights.bidsLost} lost · ${insights.bidsSent - insights.bidsWon - insights.bidsLost} open` : undefined} />
        <Stat icon={Timer} label="Estimate accuracy"
          value={pct(insights?.avgHoursVariancePercent, true)}
          hint="Avg. hours over/under estimate (completed)" />
        <Stat icon={Gauge} label="Real hourly rate"
          value={insights?.avgEffectiveHourlyRate ? formatMoney(insights.avgEffectiveHourlyRate) : "—"}
          hint="Price ÷ hours actually spent (completed)" />
        <Stat icon={Wallet} label="Revenue"
          value={insights ? formatMoney(insights.revenueCompleted) : "—"}
          hint={insights ? `${formatMoney(insights.revenueInProgress)} in progress` : undefined} />
      </div>

      <div className="bg-white rounded-2xl border border-gray-100 shadow-sm">
        <div className="flex flex-wrap items-center justify-between gap-3 px-5 py-4 border-b border-gray-100">
          <div className="flex flex-wrap gap-1.5">
            {[{ value: "active", label: "Active" }, ...PROJECT_STATUSES, { value: "all", label: "All" }].map((s) => (
              <button
                key={s.value}
                onClick={() => setFilter(s.value)}
                className={`px-3 py-1.5 rounded-lg text-xs font-medium transition-colors ${
                  filter === s.value ? "bg-slate-900 text-white" : "text-gray-500 hover:bg-gray-100"
                }`}
              >
                {s.label}
              </button>
            ))}
          </div>
          {isManager && (
            <button
              onClick={() => setCreateOpen(true)}
              className="flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium transition-colors"
            >
              <Plus className="w-4 h-4" /> New Project
            </button>
          )}
        </div>

        {projects === null ? (
          <div className="p-5 space-y-3 animate-pulse">
            {[0, 1, 2].map((i) => <div key={i} className="h-12 bg-gray-100 rounded-xl" />)}
          </div>
        ) : visible.length === 0 ? (
          <div className="py-16 text-center text-sm text-gray-400">
            <Briefcase className="w-8 h-8 mx-auto mb-2 text-gray-300" />
            No projects here yet.
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="text-left text-xs text-gray-400 border-b border-gray-100">
                  <th className="px-5 py-3 font-medium">Project</th>
                  <th className="px-3 py-3 font-medium">Status</th>
                  <th className="px-3 py-3 font-medium">Progress</th>
                  <th className="px-3 py-3 font-medium text-right">Price</th>
                  <th className="px-3 py-3 font-medium text-right">Hours (est / spent)</th>
                  <th className="px-5 py-3 font-medium">Deadline</th>
                </tr>
              </thead>
              <tbody>
                {visible.map((p) => {
                  const over = (p.metrics.estimateUsedPercent ?? 0) > 100;
                  return (
                    <tr key={p.id} onClick={() => router.push(`/projects/${p.id}`)}
                      className="border-b border-gray-50 last:border-0 hover:bg-gray-50 cursor-pointer">
                      <td className="px-5 py-3">
                        <Link href={`/projects/${p.id}`} className="font-medium text-gray-900 hover:text-indigo-600">
                          {p.title}
                        </Link>
                        <p className="text-xs text-gray-400 mt-0.5">
                          {p.lead?.name ?? "No client"}{p.platform ? ` · ${p.platform}` : ""}
                        </p>
                      </td>
                      <td className="px-3 py-3"><StatusBadge type="project" status={p.status} /></td>
                      <td className="px-3 py-3 w-36">
                        <div className="flex items-center gap-2">
                          <div className="flex-1 h-1.5 rounded-full bg-gray-100 overflow-hidden">
                            <div className="h-full bg-indigo-500 rounded-full" style={{ width: `${p.progressPercent}%` }} />
                          </div>
                          <span className="text-xs text-gray-500 w-8 text-right">{p.progressPercent}%</span>
                        </div>
                      </td>
                      <td className="px-3 py-3 text-right text-gray-700">
                        {formatMoney(p.agreedPrice ?? (p.metrics.estimateTotal || p.clientBudget), p.currency)}
                        {p.agreedPrice == null && (
                          <p className="text-[11px] text-gray-400">{p.metrics.estimateTotal ? "estimate" : p.clientBudget ? "client budget" : ""}</p>
                        )}
                      </td>
                      <td className={`px-3 py-3 text-right ${over ? "text-red-600 font-medium" : "text-gray-600"}`}>
                        {formatHours(p.metrics.estimateHours)} / {formatHours(p.metrics.loggedHours)}
                      </td>
                      <td className="px-5 py-3 text-gray-500">{p.dueDate ? formatDate(p.dueDate) : "—"}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <ProjectFormModal
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        onSaved={(p) => router.push(`/projects/${p.id}`)}
      />
    </div>
  );
}
