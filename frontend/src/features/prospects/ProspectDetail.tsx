"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { ArrowLeft, Ban, Loader2, Undo2 } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { prospectGroupsService, prospectsService, type Prospect, type ProspectGroup } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { useAuth } from "@/lib/auth-context";
import { israelDate } from "@/lib/israelTime";
import { ProspectCard } from "./ProspectCard";
import { ContactLog } from "./ContactLog";
import { MeetingsSection } from "./MeetingsSection";
import { ProspectNotes } from "@/features/notes/NotesView";
import { BoardsList } from "@/features/boards/BoardsList";
import { GroupDemos } from "@/features/demos/GroupDemos";

/** One business: its card, the meetings (prepared before, summed up after) and the communication log. */
export function ProspectDetail({ id }: { id: string }) {
  useLang();
  const router = useRouter();
  const { isManager } = useAuth();
  const [p, setP] = useState<Prospect | null>(null);
  const [groups, setGroups] = useState<ProspectGroup[]>([]);
  const [now, setNow] = useState(0);
  const [error, setError] = useState("");
  const [reload, setReload] = useState(0);
  const [logKey, setLogKey] = useState(0);

  useEffect(() => {
    let cancelled = false;
    Promise.all([prospectsService.get(id), prospectGroupsService.list()])
      .then(([x, g]) => { if (!cancelled) { setP(x); setGroups(g); setNow(Date.now()); } })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the business."))); });
    return () => { cancelled = true; };
  }, [id, reload]);

  const refreshCard = useCallback(() => setReload((n) => n + 1), []);
  // A meeting step writes to the log too.
  const refreshAll = useCallback(() => { setReload((n) => n + 1); setLogKey((n) => n + 1); }, []);

  if (error) return <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>;
  if (!p) return <div className="flex justify-center py-12"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>;

  return (
    <div className="space-y-4 max-w-6xl">
      <Link href="/prospects" className="inline-flex items-center gap-1 text-sm text-gray-500 hover:text-indigo-600">
        <ArrowLeft className="rtl:-scale-x-100 w-4 h-4" /> {tr("All businesses")}
      </Link>

      <ProspectCard prospect={p} groups={groups} now={now} canEdit={isManager} traitsOpen
        onChanged={(x) => { setP(x); setLogKey((n) => n + 1); }} onRemoved={() => router.push("/prospects")} />

      <DoNotContactPanel prospect={p} canEdit={isManager} onChanged={refreshAll} />
      {!p.doNotContact && <GroupDemos groupId={p.groupId} />}

      <div className="grid gap-4 lg:grid-cols-5">
        <div className="lg:col-span-3 space-y-4">
          <MeetingsSection prospect={p} canEdit={isManager} now={now} onChanged={refreshAll} />
          <BoardsList prospectId={p.id} prospectName={p.name} />
          <ProspectNotes prospectId={p.id} />
        </div>
        <div className="lg:col-span-2">
          <ContactLog prospectId={p.id} canEdit={isManager} doNotContact={p.doNotContact} nextContactAt={p.nextContactAt ?? null} reloadKey={logKey} onLogged={refreshCard} />
        </div>
      </div>
    </div>
  );
}

/** Mark "do not contact" (they refused) or remove the mark (they came back themselves). Both need a reason. */
function DoNotContactPanel({ prospect: p, canEdit, onChanged }: { prospect: Prospect; canEdit: boolean; onChanged: () => void }) {
  useLang();
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      if (p.doNotContact) await prospectsService.allowContact(p.id, reason.trim());
      else await prospectsService.doNotContact(p.id, reason.trim());
      setOpen(false);
      setReason("");
      onChanged();
    } catch (err) {
      setError(apiError(err, tr("Could not save.")));
    } finally {
      setBusy(false);
    }
  }

  if (!p.doNotContact && !canEdit) return null;
  return (
    <div className={`rounded-xl px-4 py-3 text-sm ${p.doNotContact ? "bg-red-50 border border-red-100" : ""}`}>
      <div className="flex flex-wrap items-center gap-2">
        {p.doNotContact ? (
          <>
            <Ban className="w-4 h-4 text-red-600" />
            <span className="text-red-800">
              <b>{tr("Do not contact")}</b>{tr("{x}{x2}. No drafts, no follow-ups; never write to them again.", { x: p.doNotContactAt ? ` ${tr("since {doNotContactAt}", { doNotContactAt: israelDate(p.doNotContactAt) })}` : "", x2: p.doNotContactReason ? `: ${p.doNotContactReason}` : "" })}
            </span>
            {canEdit && !open && (
              <button onClick={() => setOpen(true)} className="ms-auto inline-flex items-center gap-1 text-xs text-gray-600 hover:text-indigo-700">
                <Undo2 className="w-3.5 h-3.5" /> {tr("They came back themselves")}
              </button>
            )}
          </>
        ) : (
          !open && (
            <button onClick={() => setOpen(true)} className="inline-flex items-center gap-1 text-xs text-gray-500 hover:text-red-700">
              <Ban className="w-3.5 h-3.5" /> {tr("They asked not to be contacted…")}
            </button>
          )
        )}
      </div>
      {open && (
        <form onSubmit={submit} className="mt-2 flex flex-wrap items-center gap-2">
          <input autoFocus required={p.doNotContact} value={reason} onChange={(e) => setReason(e.target.value)}
            placeholder={p.doNotContact ? tr("Why — e.g. they called back themselves") : tr("Reason — e.g. said not interested, do not call")}
            className="flex-1 min-w-[240px] px-3 py-1.5 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500" />
          <button type="submit" disabled={busy}
            className={`inline-flex items-center gap-1 px-3 py-1.5 text-xs rounded-lg text-white disabled:opacity-60 ${p.doNotContact ? "bg-indigo-600 hover:bg-indigo-700" : "bg-red-600 hover:bg-red-700"}`}>
            {busy && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
            {p.doNotContact ? tr("Remove the mark") : tr("Mark “do not contact”")}
          </button>
          <button type="button" onClick={() => setOpen(false)} className="px-3 py-1.5 text-xs rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
          {!p.doNotContact && <span className="w-full text-xs text-gray-500">{tr("Planned meetings are cancelled; the business stays in the list so a new search never brings it back.")}</span>}
          {error && <span className="w-full text-xs text-red-700">{error}</span>}
        </form>
      )}
    </div>
  );
}
