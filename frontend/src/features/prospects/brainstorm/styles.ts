import type { TraitIdeaStatus } from "@/services/traitIdeas.service";

/** How a card looks in each state: open ones plain or amber, accepted green, rejected faded red (and crossed out). */
export const STATUS_STYLE: Record<TraitIdeaStatus, { card: string; badge: string }> = {
  proposed: { card: "bg-white border-gray-300", badge: "bg-gray-100 text-gray-700" },
  discussing: { card: "bg-amber-50 border-amber-300", badge: "bg-amber-100 text-amber-800" },
  accepted: { card: "bg-emerald-50 border-emerald-400", badge: "bg-emerald-100 text-emerald-800" },
  rejected: { card: "bg-red-50/60 border-red-200 opacity-70", badge: "bg-red-100 text-red-700" },
};
