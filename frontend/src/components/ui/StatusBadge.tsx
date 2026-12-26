import { msg, tr, useLang } from "@/lib/i18n";
import type { LeadStatus, DealStage, TaskStatus, TaskPriority } from "@/types";

type BadgeVariant = "lead" | "deal" | "task" | "priority" | "project";

interface StatusBadgeProps {
  type: BadgeVariant;
  status: LeadStatus | DealStage | TaskStatus | TaskPriority | string;
  className?: string;
}

const STYLES: Record<string, string> = {
  // Lead statuses (API casing)
  New:         "bg-blue-50 text-blue-700",
  Contacted:   "bg-amber-50 text-amber-700",
  Qualified:   "bg-emerald-50 text-emerald-700",
  Lost:        "bg-red-50 text-red-600",
  // Deal stages
  Negotiation: "bg-violet-50 text-violet-700",
  ClosedWon:   "bg-emerald-50 text-emerald-700",
  ClosedLost:  "bg-red-50 text-red-600",
  // Task statuses
  Pending:     "bg-gray-100 text-gray-600",
  InProgress:  "bg-blue-50 text-blue-700",
  Done:        "bg-emerald-50 text-emerald-700",
  // Project statuses
  Found:       "bg-slate-100 text-slate-700",
  Clarifying:  "bg-amber-50 text-amber-700",
  BidSent:     "bg-sky-50 text-sky-700",
  Agreed:      "bg-indigo-50 text-indigo-700",
  Delivered:   "bg-violet-50 text-violet-700",
  Paid:        "bg-emerald-50 text-emerald-700",
  // Priority
  Low:         "bg-gray-100 text-gray-500",
  Medium:      "bg-amber-50 text-amber-700",
  High:        "bg-red-50 text-red-600",
};

const LABELS: Record<string, string> = {
  New: msg("New"), Contacted: msg("Contacted"), Qualified: msg("Qualified"), Lost: msg("Lost"),
  Negotiation: msg("Negotiation"), ClosedWon: msg("Won"), ClosedLost: msg("Lost"),
  Pending: msg("Pending"), InProgress: msg("In Progress"), Done: msg("Done"),
  Low: msg("Low"), Medium: msg("Medium"), High: msg("High"),
  Found: msg("Found"), Clarifying: msg("Clarifying"), BidSent: msg("Awaiting reply"), Agreed: msg("Agreed"),
  Delivered: msg("Awaiting payment"), Paid: msg("Paid"),
};

/** A status in words, in the chosen language. */
export const statusText = (status: string) => tr(LABELS[status] ?? status);

export function StatusBadge({ status, className }: StatusBadgeProps) {
  useLang();
  return (
    <span
      className={`inline-flex items-center px-2 py-0.5 rounded-full text-xs font-medium ${
        STYLES[status] ?? "bg-gray-100 text-gray-600"
      } ${className ?? ""}`}
    >
      {tr(LABELS[status] ?? status)}
    </span>
  );
}
