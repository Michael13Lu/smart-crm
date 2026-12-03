import type { PrepaymentStatus, ProjectStatus, ReminderKind, ResourceKind } from "@/types";

export const PROJECT_STATUSES: { value: ProjectStatus; label: string; short: string; column: string }[] = [
  { value: "Found",      label: "Found",                        short: "Found",          column: "bg-slate-100 text-slate-700" },
  { value: "Clarifying", label: "Clarifying",                   short: "Clarifying",     column: "bg-amber-50 text-amber-700" },
  { value: "BidSent",    label: "Bid sent / awaiting reply",    short: "Awaiting reply", column: "bg-sky-50 text-sky-700" },
  { value: "Agreed",     label: "Agreed",                       short: "Agreed",         column: "bg-indigo-50 text-indigo-700" },
  { value: "InProgress", label: "In progress",                  short: "In progress",    column: "bg-blue-50 text-blue-700" },
  { value: "Delivered",  label: "Delivered / awaiting payment", short: "Awaiting payment", column: "bg-violet-50 text-violet-700" },
  { value: "Paid",       label: "Paid",                         short: "Paid",           column: "bg-emerald-50 text-emerald-700" },
  { value: "Lost",       label: "Lost / closed without deal",   short: "Lost",           column: "bg-red-50 text-red-600" },
];

export const statusLabel = (s: ProjectStatus) => PROJECT_STATUSES.find((x) => x.value === s)?.label ?? s;

export const PLATFORMS = ["XPlace", "Upwork", "Freelancer", "Fiverr", "LinkedIn", "Referral", "Direct", "Other"];

export const CURRENCIES = ["ILS", "USD", "EUR"];

export const PREPAYMENT: { value: PrepaymentStatus; label: string }[] = [
  { value: "None",      label: "No prepayment" },
  { value: "Requested", label: "Prepayment requested" },
  { value: "Reserved",  label: "Reserved / escrow funded" },
  { value: "Received",  label: "Prepayment received" },
];

export const RESOURCE_KINDS: { value: ResourceKind; label: string }[] = [
  { value: "Repository",    label: "Repository" },
  { value: "Documentation", label: "Docs" },
  { value: "Staging",       label: "Test / staging" },
  { value: "Production",    label: "Production" },
  { value: "Delivery",      label: "Delivered files" },
  { value: "Credentials",   label: "Where secrets are kept" },
  { value: "Other",         label: "Other" },
];

export const REMINDER_LABELS: Record<ReminderKind, string> = {
  ResponseDeadline: "Send the proposal",
  FollowUp: "Follow up with the client",
  DeliveryDeadline: "Delivery deadline",
  PaymentDue: "Payment expected",
};

/** "Not specified" — never make data up. */
export const NA = "not specified";
