import type { ContactKind, ContactOutcome, MeetingState, ProspectFinding, ProspectStatus } from "@/services/prospects.service";

export const STATUSES: ProspectStatus[] = ["Found", "Researched", "Contacted", "Replied", "Meeting", "Proposal", "Won", "Lost"];

export const STATUS_LABEL: Record<ProspectStatus, string> = {
  Found: "Found",
  Researched: "Checked",
  Contacted: "Contacted",
  Replied: "Replied",
  Meeting: "Call / meeting",
  Proposal: "Proposal",
  Won: "Won",
  Lost: "Lost",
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
  NoWebsite: "No website",
  Unreachable: "Site does not open",
  NoBooking: "No online booking",
  NotMobile: "Not mobile-friendly",
  NoContactForm: "No contact form",
  NoHttps: "No HTTPS",
  NoWhatsApp: "No WhatsApp button",
  Outdated: "Not updated for years",
};

/** Same colours as the Find work score. */
export function scoreStyle(score: number) {
  if (score >= 75) return "bg-emerald-100 text-emerald-800";
  if (score >= 60) return "bg-lime-100 text-lime-800";
  if (score >= 40) return "bg-amber-100 text-amber-800";
  return "bg-gray-100 text-gray-600";
}

export const KIND_LABEL: Record<ContactKind, string> = {
  Message: "Message",
  Call: "Call",
  Visit: "Visit",
  Meeting: "Meeting",
  Note: "Note",
};

export const OUTCOME_LABEL: Record<ContactOutcome, string> = {
  None: "No answer yet",
  NoAnswer: "Did not answer",
  Replied: "Replied",
  Interested: "Interested",
  NotNow: "Not now",
  Refused: "Refused — do not contact",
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
  Scheduled: "Planned",
  Held: "Held",
  Cancelled: "Cancelled",
  NoShow: "They did not come",
};

/** Countries offered in the forms (any other name can be typed). Empty or Israel = Israel. */
export const COUNTRIES = [
  "Israel", "Russia", "Ukraine", "Belarus", "Kazakhstan", "Georgia", "Moldova", "Cyprus",
  "United States", "Canada", "United Kingdom", "Germany", "France", "Italy", "Spain", "Netherlands", "Poland",
];
