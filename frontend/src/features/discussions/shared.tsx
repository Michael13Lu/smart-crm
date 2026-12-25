import type { DiscussionStatus } from "@/services/discussions.service";

const LOOK: Record<DiscussionStatus, string> = {
  Open: "bg-sky-50 text-sky-800", Decided: "bg-amber-100 text-amber-900", Done: "bg-emerald-50 text-emerald-800", Declined: "bg-gray-100 text-gray-700",
};
const NAME: Record<DiscussionStatus, string> = { Open: "Open", Decided: "Decided, to do", Done: "Done", Declined: "Declined" };

export function StatusBadge({ status }: { status: DiscussionStatus }) {
  return <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${LOOK[status]}`}>{NAME[status]}</span>;
}

export const when = (iso: string) => new Date(iso).toLocaleString("en-GB", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
