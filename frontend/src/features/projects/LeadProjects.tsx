"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Briefcase, Plus } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { projectsService } from "@/services/projects.service";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { formatMoney } from "@/lib/utils";
import { ProjectFormModal } from "./ProjectFormModal";
import type { ProjectSummary } from "@/types";

/** Client's orders, shown on the lead (client) page. */
export function LeadProjects({ leadId, canEdit }: { leadId: string; canEdit: boolean }) {
  useLang();
  const router = useRouter();
  const [projects, setProjects] = useState<ProjectSummary[]>([]);
  const [open, setOpen] = useState(false);

  useEffect(() => {
    projectsService.getAll({ leadId }).then(setProjects).catch(() => {});
  }, [leadId]);

  return (
    <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-6">
      <div className="flex items-center justify-between mb-4">
        <div className="flex items-center gap-2">
          <Briefcase className="w-4 h-4 text-gray-400" />
          <h2 className="text-sm font-semibold text-gray-900">{tr("Projects")}</h2>
          {projects.length > 0 && (
            <span className="text-xs bg-gray-100 text-gray-500 px-1.5 py-0.5 rounded-full">{projects.length}</span>
          )}
        </div>
        {canEdit && (
          <button onClick={() => setOpen(true)} title={tr("New project for this client")}
            className="p-1.5 rounded-lg text-gray-400 hover:text-indigo-600 hover:bg-indigo-50 transition-colors">
            <Plus className="w-4 h-4" />
          </button>
        )}
      </div>

      {projects.length === 0 ? (
        <p className="text-sm text-gray-400">{tr("No projects for this client yet.")}</p>
      ) : (
        <div className="space-y-2">
          {projects.map((p) => (
            <Link key={p.id} href={`/projects/${p.id}`}
              className="flex items-center justify-between gap-3 p-3 rounded-xl border border-gray-100 hover:border-indigo-200 hover:bg-indigo-50/30 transition-colors">
              <div className="min-w-0">
                <p className="text-sm font-medium text-gray-900 truncate">{p.title}</p>
                <p className="text-xs text-gray-400 mt-0.5">
                  {p.progressPercent}% · {formatMoney(p.agreedPrice ?? (p.metrics.estimateTotal || p.clientBudget), p.currency)}
                </p>
              </div>
              <StatusBadge type="project" status={p.status} />
            </Link>
          ))}
        </div>
      )}

      <ProjectFormModal open={open} onClose={() => setOpen(false)} initialLeadId={leadId}
        onSaved={(p) => router.push(`/projects/${p.id}`)} />
    </div>
  );
}
