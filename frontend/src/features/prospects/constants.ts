import type { ProspectFinding, ProspectNiche, ProspectStatus } from "@/services/prospects.service";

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

export const NICHE_LABEL: Record<ProspectNiche, string> = {
  Clinic: "Clinics & dentists",
  Beauty: "Beauty & fitness",
  Professional: "Accountants & lawyers",
  Auto: "Garages & workshops",
  Other: "Other",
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
