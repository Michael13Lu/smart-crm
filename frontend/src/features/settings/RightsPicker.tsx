import type { AccessRights } from "@/services/tokens.service";

/** The kinds of writing a key can be allowed, in the order shown. */
export const RIGHTS: { key: keyof AccessRights; label: string }[] = [
  { key: "notes", label: "Add notes" },
  { key: "businesses", label: "Add & update businesses, prepare demos" },
  { key: "tasks", label: "Tasks" },
  { key: "orders", label: "Clients & orders" },
  { key: "requests", label: "Take part in discussions, suggest prices" },
  { key: "jobs", label: "Find job: add vacancies, search profiles" },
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
          {x.label}
        </label>
      ))}
    </span>
  );
}
