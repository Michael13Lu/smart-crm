import { msg, tr } from "@/lib/i18n";
import type { AccessRights } from "@/services/tokens.service";

/** The kinds of writing a key can be allowed, in the order shown. */
export const RIGHTS: { key: keyof AccessRights; label: string }[] = [
  { key: "notes", label: msg("Add notes") },
  { key: "businesses", label: msg("Add & update businesses, prepare demos") },
  { key: "tasks", label: msg("Tasks") },
  { key: "orders", label: msg("Clients & orders") },
  { key: "requests", label: msg("Take part in discussions, suggest prices") },
  { key: "jobs", label: msg("Find job: add vacancies, search profiles") },
];
export const NO_RIGHTS: AccessRights = { notes: false, businesses: false, tasks: false, orders: false, requests: false, jobs: false };

/** Checkboxes for the rights, used in the form, on each key and when an assistant asks to connect. */
export function RightsPicker({ value, onChange, disabled }: { value: AccessRights; onChange: (r: AccessRights) => void; disabled?: boolean }) {
  return (
    <span className="flex flex-wrap items-center gap-x-3 gap-y-1">
      {RIGHTS.map((x) => (
        <label key={x.key} className="flex items-center gap-1.5 text-xs text-gray-600">
          <input type="checkbox" checked={value[x.key]} disabled={disabled}
            onChange={(e) => onChange({ ...value, [x.key]: e.target.checked })} />
          {tr(x.label)}
        </label>
      ))}
    </span>
  );
}
