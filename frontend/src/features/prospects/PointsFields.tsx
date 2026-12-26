"use client";

import { tr, useLang } from "@/lib/i18n";
import type { TraitKind } from "@/services/prospects.service";

export interface PointsValue { weight: number; pointsFor: string[] }

const answerLabel = (a: string) => (a === "yes" ? tr("Yes") : a === "no" ? tr("No") : a);

/** "+30 for No", or nothing when it gives no points. */
export const pointsText = (weight?: number, pointsFor?: string[]) =>
  weight && weight > 0 ? tr("+{weight} for {answerLabel}", { weight, answerLabel: (pointsFor ?? []).map(answerLabel).join(" / ") }) : "";

/** What is saved: only answers that exist, and none without points. */
export function cleanPoints(kind: TraitKind, options: string[], v: PointsValue): PointsValue {
  if (v.weight <= 0 || (kind !== "yes_no" && kind !== "choice")) return { weight: 0, pointsFor: [] };
  const answers = kind === "yes_no" ? ["yes", "no"] : options;
  return { weight: v.weight, pointsFor: v.pointsFor.filter((a) => answers.includes(a)) };
}

/** How many points a characteristic gives to a business's need, and for which answers. Used for a characteristic and for a card. */
export function PointsFields({ kind, options, value, onChange }: {
  kind: TraitKind;
  options: string[];
  value: PointsValue;
  onChange: (v: PointsValue) => void;
}) {
  useLang();
  if (kind !== "yes_no" && kind !== "choice") {
    return <p className="text-xs text-gray-500">{tr("Points work with yes/no and a choice. For a number, make a choice such as “1–3 / 4–10 / more”.")}</p>;
  }
  const answers = kind === "yes_no" ? ["no", "yes"] : options;
  return (
    <fieldset className="rounded-lg border border-gray-100 bg-gray-50/50 p-3 space-y-2">
      <legend className="px-1 text-xs font-medium text-gray-600">{tr("Points: does it mean they need you?")}</legend>
      <div className="flex flex-wrap items-center gap-2 text-sm text-gray-700">
        <label className="inline-flex items-center gap-1.5">
          <input type="number" min={0} max={100} value={value.weight} aria-label={tr("Points")}
            onChange={(e) => {
              const weight = Math.max(0, Math.min(100, Math.round(Number(e.target.value) || 0)));
              // The missing thing is what can be sold, so "no" is the usual answer
              onChange({ weight, pointsFor: weight > 0 && value.pointsFor.length === 0 && kind === "yes_no" ? ["no"] : value.pointsFor });
            }}
            className="w-20 px-2 py-1 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500" />
          {tr("points")}
        </label>
        {value.weight > 0 && <span>{tr("when the answer is")}</span>}
        {value.weight > 0 && answers.map((a) => (
          <label key={a} className="inline-flex items-center gap-1">
            <input type={kind === "yes_no" ? "radio" : "checkbox"} checked={value.pointsFor.includes(a)}
              onChange={(e) => onChange({
                ...value,
                pointsFor: kind === "yes_no" ? [a] : e.target.checked ? [...value.pointsFor, a] : value.pointsFor.filter((x) => x !== a),
              })} />
            {answerLabel(a)}
          </label>
        ))}
      </div>
      <p className="text-[11px] text-gray-500">{tr("0 = it only describes the business. The more points, the more it says about whom to call.")}</p>
    </fieldset>
  );
}
