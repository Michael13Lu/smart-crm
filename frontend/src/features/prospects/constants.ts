import { msg } from "@/lib/i18n";
import type { ContactKind, ContactOutcome, MeetingState, ProspectFinding, ProspectStatus } from "@/services/prospects.service";

export const STATUSES: ProspectStatus[] = ["Found", "Researched", "Contacted", "Replied", "Meeting", "Proposal", "Won", "Lost"];

export const STATUS_LABEL: Record<ProspectStatus, string> = {
  Found: msg("Found"),
  Researched: msg("Checked"),
  Contacted: msg("Contacted"),
  Replied: msg("Replied"),
  Meeting: msg("Call / meeting"),
  Proposal: msg("Proposal"),
  Won: msg("Won"),
  Lost: msg("Lost"),
};

export const STATUS_STYLE: Record<ProspectStatus, string> = {
  Found: "bg-gray-100 text-gray-700",
  Researched: "bg-sky-50 text-sky-700",
  Contacted: "bg-indigo-50 text-indigo-700",
  Replied: "bg-amber-50 text-amber-700",
  Meeting: "bg-violet-50 text-violet-700",
  Proposal: "bg-orange-50 text-orange-700",
  Won: "bg-emerald-50 text-emerald-700",
  Lost: "bg-gray-100 text-gray-400",
};

export const FINDING_LABEL: Record<ProspectFinding, string> = {
  NoWebsite: msg("No website"),
  Unreachable: msg("Site does not open"),
  NoBooking: msg("No online booking"),
  NotMobile: msg("Not mobile-friendly"),
  NoContactForm: msg("No contact form"),
  NoHttps: msg("No HTTPS"),
  NoWhatsApp: msg("No WhatsApp button"),
  Outdated: msg("Not updated for years"),
};

/** Same colours as the Find work score. */
export function scoreStyle(score: number) {
  if (score >= 75) return "bg-emerald-100 text-emerald-800";
  if (score >= 60) return "bg-lime-100 text-lime-800";
  if (score >= 40) return "bg-amber-100 text-amber-800";
  return "bg-gray-100 text-gray-600";
}

export const KIND_LABEL: Record<ContactKind, string> = {
  Message: msg("Message"),
  Call: msg("Call"),
  Visit: msg("Visit"),
  Meeting: msg("Meeting"),
  Note: msg("Note"),
};

export const OUTCOME_LABEL: Record<ContactOutcome, string> = {
  None: msg("No answer yet"),
  NoAnswer: msg("Did not answer"),
  Replied: msg("Replied"),
  Interested: msg("Interested"),
  NotNow: msg("Not now"),
  Refused: msg("Refused — do not contact"),
};

export const OUTCOME_STYLE: Record<ContactOutcome, string> = {
  None: "bg-gray-100 text-gray-600",
  NoAnswer: "bg-gray-100 text-gray-600",
  Replied: "bg-amber-50 text-amber-800",
  Interested: "bg-emerald-50 text-emerald-700",
  NotNow: "bg-sky-50 text-sky-700",
  Refused: "bg-red-50 text-red-700",
};

export const MEETING_STATE_LABEL: Record<MeetingState, string> = {
  Scheduled: msg("Planned"),
  Held: msg("Held"),
  Cancelled: msg("Cancelled"),
  NoShow: msg("They did not come"),
};

/** Countries offered in the forms (any other name can be typed). Empty or Israel = Israel. */
export const COUNTRIES = [
  msg("Israel"), msg("Russia"), msg("Ukraine"), msg("Belarus"), msg("Kazakhstan"), msg("Georgia"), msg("Moldova"), msg("Cyprus"),
  msg("United States"), msg("Canada"), msg("United Kingdom"), msg("Germany"), msg("France"), msg("Italy"), msg("Spain"), msg("Netherlands"), msg("Poland"),
];
