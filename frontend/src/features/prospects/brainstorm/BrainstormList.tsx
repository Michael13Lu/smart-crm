"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, Lightbulb, Loader2 } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { boardKey, traitIdeasService, type BrainstormSummary } from "@/services/traitIdeas.service";
import { apiError } from "@/services/projects.service";

/** Every brainstorm board: all businesses, then each group, with how far its discussion got. */
export function BrainstormList() {
  useLang();
  const [boards, setBoards] = useState<BrainstormSummary[] | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    traitIdeasService.boards().then(setBoards).catch((e) => setError(apiError(e, tr("Could not load the boards."))));
  }, []);

  return (
    <div className="max-w-4xl space-y-4">
      <Link href="/prospects" className="inline-flex items-center gap-1 text-sm text-gray-500 hover:text-indigo-600">
        <ArrowLeft className="rtl:-scale-x-100 w-4 h-4" /> {tr("Prospects")}
      </Link>
      <div className="bg-white border border-gray-100 rounded-xl p-4 space-y-1">
        <h2 className="text-base font-semibold text-gray-900 inline-flex items-center gap-2">
          <Lightbulb className="w-5 h-5 text-amber-500" /> {tr("Brainstorm characteristics")}
        </h2>
        <p className="text-sm text-gray-600">
          {tr("Pick a kind of business (not one business) and think together — you, your model here, or your assistant — about what to describe such businesses by. Each card says why it matters and how to check it. Argue for and against; only you accept or reject a card. An accepted card becomes a characteristic of that group, ready to be marked on each business.")}
        </p>
      </div>

      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}
      {!boards && !error && <Loader2 className="w-5 h-5 animate-spin text-gray-400" />}
      <div className="grid gap-3 sm:grid-cols-2">
        {boards?.map((b) => (
          <Link key={boardKey(b.groupId)} href={`/prospects/brainstorm/${boardKey(b.groupId)}`}
            className="bg-white border border-gray-100 rounded-xl p-4 hover:border-indigo-300 hover:shadow-sm transition">
            <div className="flex items-baseline justify-between gap-2">
              <span className="font-medium text-gray-900">{b.groupId ? b.title : tr("All businesses (any kind)")}</span>
              <span className="text-xs text-gray-500 shrink-0">{tr("{n} business|{n} businesses", { n: b.businesses })}</span>
            </div>
            <div className="mt-2 flex flex-wrap gap-2 text-xs">
              {b.open + b.accepted + b.rejected === 0 ? (
                <span className="text-gray-400">{tr("No cards yet — start the brainstorm")}</span>
              ) : (
                <>
                  {b.open > 0 && <span className="px-2 py-0.5 rounded-full bg-amber-50 text-amber-800">{tr("{open} open", { open: b.open })}</span>}
                  {b.accepted > 0 && <span className="px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-800">{tr("{accepted} accepted", { accepted: b.accepted })}</span>}
                  {b.rejected > 0 && <span className="px-2 py-0.5 rounded-full bg-red-50 text-red-700">{tr("{rejected} rejected", { rejected: b.rejected })}</span>}
                </>
              )}
            </div>
          </Link>
        ))}
      </div>
    </div>
  );
}
