"use client";

import { useState } from "react";
import Link from "next/link";
import {
  AlertTriangle, Ban, CalendarClock, CheckCircle2, CircleHelp, Copy, ExternalLink, Globe, Loader2, Mail, MessageCircle, Pencil, Phone,
  MapPinned, RefreshCw, Send, Star, Trash2, UserPlus, XCircle,
} from "lucide-react";
import { locale, tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import {
  isIsrael, placeUrl, prospectsService, whatsappNumber, type Prospect, type ProspectGroup, type ProspectLanguage,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { ProspectForm } from "./ProspectForm";
import { AssistantDrafts } from "./AssistantDrafts";
import { BusinessTraits } from "./BusinessTraits";
import { FINDING_LABEL, OUTCOME_LABEL, OUTCOME_STYLE, STATUS_LABEL, STATUS_STYLE, scoreStyle } from "./constants";
import { israelDateTime } from "@/lib/israelTime";

interface Props {
  prospect: Prospect;
  groups: ProspectGroup[];
  now: number;
  canEdit: boolean;
  onChanged: (p: Prospect) => void;
  onRemoved: (id: string) => void;
  /** The business's own page: its characteristics start open. */
  traitsOpen?: boolean;
}

function siteHref(site: string) {
  return /^https?:\/\//i.test(site) ? site : `https://${site}`;
}

function days(iso: string, now: number) {
  const d = Math.round((new Date(iso).getTime() - now) / 86400000);
  if (d === 0) return tr("today");
  return d > 0 ? tr("in {n} day|in {n} days", { n: d }) : tr("{n} day overdue|{n} days overdue", { n: -d });
}

export function ProspectCard({ prospect: p, groups, now, canEdit, onChanged, onRemoved, traitsOpen }: Props) {
  useLang();
  const [editing, setEditing] = useState(false);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState("");
  // A draft belongs to the data it was written from: editing or re-checking the business hides it.
  const [draft_, setDraft] = useState<{ text: string; for: string } | null>(null);
  const message = draft_ && draft_.for === p.updatedAt ? draft_.text : null;
  const setMessage = (text: string | null) => setDraft(text === null ? null : { text, for: p.updatedAt });
  const [lang, setLang] = useState<ProspectLanguage>(p.language);
  const [kind, setKind] = useState<"first" | "followup">(p.contactCount > 0 ? "followup" : "first");
  const [copied, setCopied] = useState(false);

  async function run(name: string, action: () => Promise<Prospect | void>) {
    setBusy(name);
    setError("");
    try {
      const result = await action();
      if (result) onChanged(result);
    } catch (e) {
      setError(apiError(e, tr("Something went wrong.")));
    } finally {
      setBusy(null);
    }
  }

  async function draft(l = lang, k = kind) {
    setLang(l);
    setKind(k);
    setCopied(false);
    await run("message", async () => setMessage(await prospectsService.message(p.id, l, k)));
  }

  async function copy() {
    if (message === null) return;
    await navigator.clipboard.writeText(message);
    setCopied(true);
  }

  if (editing) {
    return <ProspectForm prospect={p} groups={groups} onCancel={() => setEditing(false)} onSaved={(x) => { setEditing(false); onChanged(x); }} />;
  }

  const wa = whatsappNumber(p.phone);
  const due = !p.doNotContact && p.nextContactAt && new Date(p.nextContactAt).getTime() <= now && p.status !== "Won" && p.status !== "Lost";
  const audited = p.auditedAt && p.siteReachable;
  const checks: [string, boolean | null | undefined][] = [
    ["HTTPS", p.https], [tr("Mobile"), p.mobileFriendly], [tr("Booking"), p.hasBooking], [tr("Form"), p.hasContactForm], ["WhatsApp", p.hasWhatsApp],
  ];
  const btn = "inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border disabled:opacity-60";

  return (
    <div className={`bg-white border rounded-xl p-4 transition-colors ${due ? "border-red-200" : "border-gray-100 hover:border-indigo-200"}`}>
      <div className="flex flex-wrap items-center gap-2">
        {p.score != null ? (
          <span className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-lg text-sm font-semibold ${scoreStyle(p.score)}`}
            title={p.points?.need != null ? tr("Counted from the characteristics with points, whether they can pay and how easy they are to reach")
              : tr("How promising the business is (0–100), from your research")}>
            <Star className="w-3.5 h-3.5" />{p.score}
          </span>
        ) : (
          <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-lg text-xs text-gray-500 border border-dashed border-gray-300"
            title={tr("Not scored yet — this is not the same as a score of 0")}>
            <Star className="w-3 h-3" />{tr("Not scored")}
          </span>
        )}
        <Link href={`/prospects/${p.id}`} className="text-sm font-semibold text-gray-900 hover:text-indigo-700 hover:underline"
          title={tr("Open the business: log, meetings, score")}>{p.name}</Link>
        <span className={`text-xs px-2 py-0.5 rounded-full ${STATUS_STYLE[p.status]}`}>{tr(STATUS_LABEL[p.status])}</span>
        <span className="text-xs text-gray-500">{[p.groupName ?? tr("No group"), p.city, isIsrael(p.country) ? null : p.country].filter(Boolean).join(" · ")}</span>
        {p.doNotContact && (
          <span className="inline-flex items-center gap-1 text-xs px-2 py-0.5 rounded-full bg-red-50 text-red-700"
            title={p.doNotContactReason ?? undefined}>
            <Ban className="w-3 h-3" />{tr("Do not contact")}
          </span>
        )}
        {p.lastOutcome && !p.doNotContact && (
          <span className={`text-xs px-2 py-0.5 rounded-full ${OUTCOME_STYLE[p.lastOutcome]}`}>{tr(OUTCOME_LABEL[p.lastOutcome])}</span>
        )}
        {p.nextMeetingAt && (
          <span className={`inline-flex items-center gap-1 text-xs px-2 py-0.5 rounded-full ${new Date(p.nextMeetingAt).getTime() < now ? "bg-red-50 text-red-700" : "bg-violet-50 text-violet-700"}`}
            title={new Date(p.nextMeetingAt).getTime() < now ? tr("The meeting time has passed: open the business and sum it up") : tr("Planned meeting (Israel time)")}>
            <CalendarClock className="w-3 h-3" />{israelDateTime(p.nextMeetingAt)}
          </span>
        )}
        {!p.doNotContact && p.nextContactAt && p.status !== "Won" && p.status !== "Lost" && (
          <span className={`text-xs ${due ? "text-red-600 font-medium" : "text-gray-500"}`}>
            {tr("· follow up {nextContactAt}", { nextContactAt: days(p.nextContactAt, now) })}
          </span>
        )}
      </div>

      {p.points && (
        <p className="mt-1.5 flex flex-wrap gap-x-3 gap-y-0.5 text-xs text-gray-600">
          {p.points.need === null ? (
            <span>{tr("Need: not known yet, {n} characteristic with points to check|Need: not known yet, {n} characteristics with points to check", { n: p.points.total })}</span>
          ) : (
            <>
              <span title={tr("{earned} of {possible} points", { earned: p.points.earned, possible: p.points.possible })}>{tr("Need")} <b>{p.points.need}</b> {tr("({earned} of {possible} points)", { earned: p.points.earned, possible: p.points.possible })}</span>
              <span title={tr("From the kind of business and its reviews, or as you set it")}>{tr("Can pay")} <b>{p.points.value}</b></span>
              <span title={tr("From the phone, contact person and language, or as you set it")}>{tr("Reach")} <b>{p.points.reach}</b></span>
              {p.points.checked < p.points.total ? (
                <span className="text-amber-700" title={tr("What is not checked gives no points: the need may turn out higher")}>
                  {tr("only {checked} of {total} checked", { checked: p.points.checked, total: p.points.total })}
                </span>
              ) : <span className="text-emerald-700">{tr("all {total} checked", { total: p.points.total })}</span>}
            </>
          )}
        </p>
      )}

      <div className="flex flex-wrap gap-x-4 gap-y-1 mt-2 text-xs text-gray-600">
        {p.phone && <a href={`tel:${p.phone}`} className="inline-flex items-center gap-1 hover:text-indigo-600"><Phone className="w-3.5 h-3.5" />{p.phone}</a>}
        {p.website && (
          <a href={siteHref(p.website)} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 hover:text-indigo-600">
            <Globe className="w-3.5 h-3.5" />{p.website}
          </a>
        )}
        {p.email && <a href={`mailto:${p.email}`} className="inline-flex items-center gap-1 hover:text-indigo-600"><Mail className="w-3.5 h-3.5" />{p.email}</a>}
        {p.socialUrl && (
          <a href={p.socialUrl} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 hover:text-indigo-600">
            <ExternalLink className="w-3.5 h-3.5" />{tr("Social page")}
          </a>
        )}
        {p.placeId && (
          <a href={placeUrl(p.placeId, p.name)} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 hover:text-indigo-600"
            title={tr("Linked to this Google place: a Google search shows it as “in the list”")}>
            <MapPinned className="w-3.5 h-3.5" />Google Maps
          </a>
        )}
        {p.contactPerson && <span>{tr("Contact: {contactPerson}", { contactPerson: p.contactPerson })}</span>}
        {p.contactCount > 0 && <span>{tr("Contacted {contactCount}×", { contactCount: p.contactCount })}</span>}
      </div>

      {/* What the site check found */}
      <div className="flex flex-wrap items-center gap-1.5 mt-2">
        {audited && checks.map(([label, ok]) => (
          <span key={label} className={`inline-flex items-center gap-1 text-xs px-2 py-0.5 rounded-full ${ok ? "bg-emerald-50 text-emerald-700" : "bg-red-50 text-red-700"}`}>
            {ok ? <CheckCircle2 className="w-3 h-3" /> : <XCircle className="w-3 h-3" />}{label}
          </span>
        ))}
        {p.findings.filter((f) => !audited || f === "Outdated").map((f) => (
          <span key={f} className="inline-flex items-center gap-1 text-xs px-2 py-0.5 rounded-full bg-amber-50 text-amber-800"
            title={f === "NoWebsite" && p.websiteSearchedAt ? tr("Looked on {x}", { x: new Date(p.websiteSearchedAt).toLocaleDateString(locale()) }) : undefined}>
            <AlertTriangle className="w-3 h-3" />{tr(FINDING_LABEL[f])}
            {f === "Outdated" && p.copyrightYear ? ` (© ${p.copyrightYear})` : ""}
            {f === "NoWebsite" && p.websiteSearchNote ? ` (${p.websiteSearchNote})` : ""}
          </span>
        ))}
        {p.websiteState === "Unknown" && (
          <span className="inline-flex items-center gap-1 text-xs px-2 py-0.5 rounded-full bg-gray-100 text-gray-600"
            title={tr("Nobody has looked for this business's website yet, so the message does not mention one. Edit → tick “No website” once you have looked.")}>
            <CircleHelp className="w-3 h-3" />{tr("Site not checked")}
          </span>
        )}
        {p.auditError && <span className="text-xs text-gray-500">{trServer(p.auditError)}</span>}
      </div>

      {(p.problem || p.offer) && (
        <dl className="mt-2 grid sm:grid-cols-2 gap-x-4 gap-y-1 text-sm">
          {p.problem && <div><dt className="text-xs font-medium text-gray-500">{tr("Problem")}</dt><dd className="text-gray-700 whitespace-pre-line">{p.problem}</dd></div>}
          {p.offer && <div><dt className="text-xs font-medium text-gray-500">{tr("What to offer")}</dt><dd className="text-gray-700 whitespace-pre-line">{p.offer}</dd></div>}
        </dl>
      )}
      {p.notes && <p className="text-sm text-gray-700 mt-2 whitespace-pre-line">{p.notes}</p>}

      <div className="flex flex-wrap items-center gap-2 mt-3">
        {!p.doNotContact && <button onClick={() => (message === null ? draft() : setMessage(null))} disabled={busy !== null}
          className={`${btn} border-indigo-200 bg-indigo-600 text-white hover:bg-indigo-700`}>
          {busy === "message" ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <MessageCircle className="w-3.5 h-3.5" />}
          {message === null ? tr("Write message") : tr("Hide message")}
        </button>}
        {canEdit && !p.doNotContact && (
          <button onClick={() => run("contacted", () => prospectsService.contacted(p.id))} disabled={busy !== null}
            className={`${btn} border-emerald-200 text-emerald-700 hover:bg-emerald-50`}
            title={tr("Marks a message or call as done and plans a follow-up in 4 days")}>
            {busy === "contacted" ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Send className="rtl:-scale-x-100 w-3.5 h-3.5" />} {tr("I contacted them")}
          </button>
        )}
        {canEdit && p.website && (
          <button onClick={() => run("audit", () => prospectsService.audit(p.id))} disabled={busy !== null}
            className={`${btn} border-gray-200 text-gray-700 hover:bg-gray-50`}>
            {busy === "audit" ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <RefreshCw className="w-3.5 h-3.5" />} {tr("Check site")}
          </button>
        )}
        {p.leadId ? (
          <Link href={`/leads/${p.leadId}`} className={`${btn} border-indigo-100 bg-indigo-50 text-indigo-700 hover:bg-indigo-100`}>
            <UserPlus className="w-3.5 h-3.5" /> {tr("Open client")}
          </Link>
        ) : canEdit && (
          <button onClick={() => run("client", () => prospectsService.makeClient(p.id))} disabled={busy !== null}
            className={`${btn} border-gray-200 text-gray-700 hover:bg-gray-50`}>
            <UserPlus className="w-3.5 h-3.5" /> {tr("Make client")}
          </button>
        )}
        {canEdit && (
          <>
            <button onClick={() => setEditing(true)} className={`${btn} border-transparent text-gray-500 hover:bg-gray-100`}>
              <Pencil className="w-3.5 h-3.5" /> {tr("Edit")}
            </button>
            <button disabled={busy !== null}
              onClick={() => { if (window.confirm(tr("Delete {name}?", { name: p.name }))) run("delete", async () => { await prospectsService.remove(p.id); onRemoved(p.id); }); }}
              className={`${btn} border-transparent text-gray-400 hover:text-red-600 hover:bg-red-50`}>
              <Trash2 className="w-3.5 h-3.5" />
            </button>
          </>
        )}
      </div>

      {error && <p className="text-sm text-red-700 mt-2">{error}</p>}

      <BusinessTraits prospect={p} groups={groups} canEdit={canEdit} defaultOpen={traitsOpen} onChanged={onChanged} />

      {(p.draftCount ?? 0) > 0 && <AssistantDrafts prospect={p} canEdit={canEdit} />}

      {message !== null && (
        <div className="mt-3 border border-gray-100 rounded-lg p-3 bg-gray-50 space-y-2">
          <div className="flex flex-wrap items-center gap-1">
            {(["he", "ru", "en"] as ProspectLanguage[]).map((l) => (
              <button key={l} onClick={() => draft(l, kind)}
                className={`px-2.5 py-1 text-xs rounded-md ${lang === l ? "bg-indigo-600 text-white" : "text-gray-600 hover:bg-gray-200"}`}>
                {l === "he" ? "עברית" : l === "ru" ? "Русский" : "English"}
              </button>
            ))}
            <span className="mx-1 text-gray-300">|</span>
            <button onClick={() => draft(lang, "first")}
              className={`px-2.5 py-1 text-xs rounded-md ${kind === "first" ? "bg-gray-800 text-surface" : "text-gray-600 hover:bg-gray-200"}`}>{tr("First message")}</button>
            <button onClick={() => draft(lang, "followup")}
              className={`px-2.5 py-1 text-xs rounded-md ${kind === "followup" ? "bg-gray-800 text-surface" : "text-gray-600 hover:bg-gray-200"}`}>{tr("Follow-up")}</button>
          </div>
          <textarea rows={9} dir={lang === "he" ? "rtl" : "ltr"} value={message} onChange={(e) => { setMessage(e.target.value); setCopied(false); }}
            className="w-full px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500" />
          <div className="flex flex-wrap items-center gap-2">
            <button onClick={copy} className={`${btn} border-gray-200 bg-white text-gray-700 hover:bg-gray-50`}>
              <Copy className="w-3.5 h-3.5" /> {copied ? tr("Copied") : tr("Copy")}
            </button>
            {wa && (
              <a href={`https://wa.me/${wa}?text=${encodeURIComponent(message)}`} target="_blank" rel="noopener noreferrer"
                className={`${btn} border-emerald-200 bg-emerald-600 text-white hover:bg-emerald-700`}>
                <MessageCircle className="w-3.5 h-3.5" /> {tr("Open in WhatsApp")}
              </a>
            )}
            {p.email && (
              <a href={`mailto:${p.email}?body=${encodeURIComponent(message)}`}
                className={`${btn} border-gray-200 bg-white text-gray-700 hover:bg-gray-50`}>
                <Mail className="w-3.5 h-3.5" /> {tr("Open in email")}
              </a>
            )}
            <span className="text-xs text-gray-500">{tr("Read it, adjust, send it yourself — then press “I contacted them”.")}</span>
          </div>
        </div>
      )}
    </div>
  );
}
