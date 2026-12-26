"use client";

import { useEffect, useState } from "react";
import { Bot, Copy, Loader2, Mail, MessageCircle, Trash2 } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { prospectsService, whatsappNumber, type Prospect, type ProspectDraft } from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { israelDateTime } from "@/lib/israelTime";

const btn = "inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg border disabled:opacity-60";
const CHANNEL: Record<ProspectDraft["channel"], string> = {
  whatsapp: "WhatsApp", email: msg("E-mail"), facebook: "Facebook", instagram: "Instagram", other: msg("Message"),
};

interface Props {
  prospect: Prospect;
  canEdit: boolean;
}

/**
 * Messages an AI assistant (Muse, Claude…) prepared for this business through the MCP connection. The CRM never sends
 * them: the user reads, copies or opens one in WhatsApp, sends it himself and then presses “I contacted them”.
 */
export function AssistantDrafts({ prospect: p, canEdit }: Props) {
  useLang();
  const [items, setItems] = useState<ProspectDraft[] | null>(null);
  const [copied, setCopied] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let alive = true;
    prospectsService.drafts(p.id)
      .then((d) => { if (alive) setItems(d); })
      .catch((e) => { if (alive) setError(apiError(e, tr("Could not load the drafts."))); });
    return () => { alive = false; };
  }, [p.id, p.draftCount, p.updatedAt]);

  async function copy(d: ProspectDraft) {
    await navigator.clipboard.writeText(d.text);
    setCopied(d.id);
  }

  async function remove(d: ProspectDraft) {
    if (!window.confirm(tr("Throw away the {channel} draft?", { channel: tr(CHANNEL[d.channel]) }))) return;
    setBusy(d.id);
    setError("");
    try {
      await prospectsService.removeDraft(p.id, d.id);
      setItems((list) => list?.filter((x) => x.id !== d.id) ?? null);
    } catch (e) {
      setError(apiError(e, tr("Could not delete the draft.")));
    } finally {
      setBusy(null);
    }
  }

  if (error) return <p className="text-sm text-red-700 mt-2">{error}</p>;
  if (!items || items.length === 0) return null;
  const wa = whatsappNumber(p.phone);

  return (
    <div className="mt-3 space-y-2">
      {items.map((d) => (
        <div key={d.id} className="border border-sky-100 rounded-lg p-3 bg-sky-50/60 space-y-2">
          <div className="flex flex-wrap items-center gap-2 text-xs text-sky-900">
            <Bot className="w-3.5 h-3.5" />
            <span className="font-medium">{tr("{channel} draft by {authorName}", { channel: tr(CHANNEL[d.channel]), authorName: d.authorName })}</span>
            <span className="text-sky-700">· {d.language === "he" ? "עברית" : d.language === "ru" ? "Русский" : "English"} · {israelDateTime(d.updatedAt)}</span>
          </div>
          <p dir={d.language === "he" ? "rtl" : "ltr"} className="text-sm text-gray-800 whitespace-pre-line bg-white border border-gray-100 rounded-lg px-3 py-2">
            {d.text}
          </p>
          <div className="flex flex-wrap items-center gap-2">
            <button onClick={() => copy(d)} className={`${btn} border-gray-200 bg-white text-gray-700 hover:bg-gray-50`}>
              <Copy className="w-3.5 h-3.5" /> {copied === d.id ? tr("Copied") : tr("Copy")}
            </button>
            {d.channel === "whatsapp" && wa && !p.doNotContact && (
              <a href={`https://wa.me/${wa}?text=${encodeURIComponent(d.text)}`} target="_blank" rel="noopener noreferrer"
                className={`${btn} border-emerald-200 bg-emerald-600 text-white hover:bg-emerald-700`}>
                <MessageCircle className="w-3.5 h-3.5" /> {tr("Open in WhatsApp")}
              </a>
            )}
            {d.channel === "email" && p.email && !p.doNotContact && (
              <a href={`mailto:${p.email}?body=${encodeURIComponent(d.text)}`}
                className={`${btn} border-gray-200 bg-white text-gray-700 hover:bg-gray-50`}>
                <Mail className="w-3.5 h-3.5" /> {tr("Open in email")}
              </a>
            )}
            {canEdit && (
              <button onClick={() => remove(d)} disabled={busy !== null}
                className={`${btn} border-transparent text-gray-400 hover:text-red-600 hover:bg-red-50`} title={tr("Throw the draft away")}>
                {busy === d.id ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Trash2 className="w-3.5 h-3.5" />}
              </button>
            )}
            <span className="text-xs text-gray-500">{tr("Not sent. Read it, send it yourself — then press “I contacted them”.")}</span>
          </div>
        </div>
      ))}
    </div>
  );
}
