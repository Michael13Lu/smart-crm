"use client";

import { useEffect, useState } from "react";
import { Loader2, X } from "lucide-react";
import { apiError } from "@/services/projects.service";
import { serviceOffersService, type PriceChange } from "@/services/prospects.service";
import { FIELD_LABEL } from "./shared";

const when = (iso: string) => new Date(iso).toLocaleString("en-GB", { day: "numeric", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" });

/** Who changed what and when, with the old and the new value: of one item, or of the whole list. */
export function PriceHistory({ offerId, name, onClose }: { offerId?: string; name?: string; onClose: () => void }) {
  const [list, setList] = useState<PriceChange[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let cancelled = false;
    serviceOffersService.history(offerId).then((x) => { if (!cancelled) setList(x); })
      .catch((e) => { if (!cancelled) setError(apiError(e, "Could not load the history.")); });
    return () => { cancelled = true; };
  }, [offerId]);

  return (
    <section className="space-y-2 rounded-xl border border-gray-200 bg-white p-4">
      <div className="flex items-center gap-2">
        <h3 dir="auto" className="min-w-0 flex-1 break-words text-sm font-semibold text-gray-900">{name ? `History: ${name}` : "History of the price list"}</h3>
        <button onClick={onClose} aria-label="Close the history" className="rounded-lg p-1.5 text-gray-500 hover:bg-gray-100"><X className="h-4 w-4" /></button>
      </div>
      {error && <p role="alert" className="text-sm text-red-700">{error}</p>}
      {!list && !error && <Loader2 className="h-5 w-5 animate-spin text-gray-400" />}
      {list?.length === 0 && <p className="text-sm text-gray-500">No changes yet.</p>}
      <ul className="max-h-80 divide-y divide-gray-50 overflow-y-auto">
        {list?.map((c) => (
          <li key={c.id} className="py-2 text-sm">
            <p className="text-xs text-gray-500">{when(c.createdAt)} · {c.author}{c.byUser ? "" : " (assistant)"}</p>
            <p dir="auto" className="whitespace-pre-line break-words text-gray-800">
              {!offerId && <b className="font-medium">{c.offerName}: </b>}
              {c.field === "Added" ? <>added. {c.newValue}</> : c.field === "Deleted" ? <>deleted. {c.oldValue}</>
                : <>{FIELD_LABEL[c.field] ?? c.field}: <span className="text-gray-500 line-through">{c.oldValue ?? "empty"}</span> → {c.newValue ?? "empty"}</>}
            </p>
          </li>
        ))}
      </ul>
    </section>
  );
}
