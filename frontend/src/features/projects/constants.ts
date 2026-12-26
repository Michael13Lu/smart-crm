import { msg, tr } from "@/lib/i18n";
import type { PrepaymentStatus, ProjectStatus, ReminderKind, ResourceKind } from "@/types";

export const PROJECT_STATUSES: { value: ProjectStatus; label: string; short: string; column: string }[] = [
  { value: "Found",      label: msg("Found"),                        short: msg("Found"),          column: "bg-slate-100 text-slate-700" },
  { value: "Clarifying", label: msg("Clarifying"),                   short: msg("Clarifying"),     column: "bg-amber-50 text-amber-700" },
  { value: "BidSent",    label: msg("Bid sent / awaiting reply"),    short: msg("Awaiting reply"), column: "bg-sky-50 text-sky-700" },
  { value: "Agreed",     label: msg("Agreed"),                       short: msg("Agreed"),         column: "bg-indigo-50 text-indigo-700" },
  { value: "InProgress", label: msg("In progress"),                  short: msg("In progress"),    column: "bg-blue-50 text-blue-700" },
  { value: "Delivered",  label: msg("Delivered / awaiting payment"), short: msg("Awaiting payment"), column: "bg-violet-50 text-violet-700" },
  { value: "Paid",       label: msg("Paid"),                         short: msg("Paid"),           column: "bg-emerald-50 text-emerald-700" },
  { value: "Lost",       label: msg("Lost / closed without deal"),   short: msg("Lost"),           column: "bg-red-50 text-red-600" },
];

export const statusLabel = (s: ProjectStatus) => tr(PROJECT_STATUSES.find((x) => x.value === s)?.label ?? s);

export const PLATFORMS = ["XPlace", "Upwork", "Freelancer", "Fiverr", "LinkedIn", msg("Referral"), msg("Direct"), msg("Other")];

export const CURRENCIES = ["ILS", "USD", "EUR"];

export const PREPAYMENT: { value: PrepaymentStatus; label: string }[] = [
  { value: "None",      label: msg("No prepayment") },
  { value: "Requested", label: msg("Prepayment requested") },
  { value: "Reserved",  label: msg("Reserved / escrow funded") },
  { value: "Received",  label: msg("Prepayment received") },
];

export const RESOURCE_KINDS: { value: ResourceKind; label: string }[] = [
  { value: "Repository",    label: msg("Repository") },
  { value: "Documentation", label: msg("Docs") },
  { value: "Staging",       label: msg("Test / staging") },
  { value: "Production",    label: msg("Production") },
  { value: "Delivery",      label: msg("Delivered files") },
  { value: "Credentials",   label: msg("Where secrets are kept") },
  { value: "Other",         label: msg("Other") },
];

export const REMINDER_LABELS: Record<ReminderKind, string> = {
  ResponseDeadline: msg("Send the proposal"),
  FollowUp: msg("Follow up with the client"),
  DeliveryDeadline: msg("Delivery deadline"),
  PaymentDue: msg("Payment expected"),
};

/** "Not specified" — never make data up. */
export const NA = msg("not specified");
