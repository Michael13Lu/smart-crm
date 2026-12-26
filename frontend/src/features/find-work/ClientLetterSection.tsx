"use client";

import { useState } from "react";
import Link from "next/link";
import { AlertTriangle, Check, CheckCircle2, Copy, ExternalLink, Loader2, Mail, Plus, Send } from "lucide-react";
import { locale, msg, tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import {
  DEFAULT_LETTER_QUESTIONS, findWorkService, MAX_LETTER_NOTE, MAX_LETTER_QUESTIONS, type JobLead, type LetterLanguage,
} from "@/services/findWork.service";
import { apiError } from "@/services/projects.service";

const LANGUAGES: { value: LetterLanguage; label: string }[] = [
  { value: "auto", label: msg("The listing's language") },
  { value: "en", label: "English" },
  { value: "ru", label: "Русский" },
  { value: "he", label: "עברית" },
];

/**
 * "Letter to the client": the check's questions (edited by the user) go into a first message to the client, written by
 * a model in the listing's language. The CRM sends nothing: the user reads it, fixes it and pastes it on the platform.
 */
export function ClientLetterSection({ lead, questions, onUpdated }: {
  lead: JobLead;
  questions: string[];
  onUpdated: (lead: JobLead) => void;
}) {
  useLang();
  const letter = lead.letter;
  const [open, setOpen] = useState(!!letter);
  // The main questions first: a client answers a short list; the rest are one click away
  const [asks, setAsks] = useState((letter?.questions ?? questions.slice(0, DEFAULT_LETTER_QUESTIONS)).join("\n"));
  const [language, setLanguage] = useState<LetterLanguage>(letter?.language ?? "auto");
  const [note, setNote] = useState("");
  const [text, setText] = useState(letter?.text ?? "");
  const [busy, setBusy] = useState(false);
  const [copied, setCopied] = useState(false);
  const [error, setError] = useState("");
  const [sending, setSending] = useState(false);
  const [recorded, setRecorded] = useState(false);

  const list = asks.split("\n").map((q) => q.trim()).filter(Boolean);
  const more = questions.filter((q) => !list.includes(q.trim()));

  async function markSent() {
    setSending(true);
    setError("");
    try {
      onUpdated(await findWorkService.letterSent(lead.id, text.trim()));
      setRecorded(true);
    } catch (e) {
      setError(apiError(e, tr("Could not record the letter.")));
    } finally {
      setSending(false);
    }
  }

  async function write() {
    setBusy(true);
    setError("");
    try {
      const updated = await findWorkService.writeLetter(lead.id, { questions: list, language, note: note.trim() || null });
      setText(updated.letter?.text ?? "");
      onUpdated(updated);
    } catch (e) {
      setError(apiError(e, tr("The letter could not be written.")));
    } finally {
      setBusy(false);
    }
  }

  async function copy() {
    try {
      await navigator.clipboard.writeText(text);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      setError(tr("Could not copy: select the text and copy it by hand."));
    }
  }

  if (!open) {
    return (
      <button type="button" onClick={() => setOpen(true)}
        className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg border border-violet-200 text-violet-700 hover:bg-violet-50">
        <Mail className="w-3.5 h-3.5" /> {tr("Write a letter to the client with these questions")}
      </button>
    );
  }

  const tooMany = list.length > MAX_LETTER_QUESTIONS;
  return (
    <div className="bg-white border border-violet-200 rounded-lg p-3 space-y-3">
      <p className="text-xs font-semibold text-gray-700 flex items-center gap-1">
        <Mail className="w-3.5 h-3.5 text-violet-500" /> {tr("Letter to the client")}
      </p>

      <div className="space-y-1">
        <label className="block text-xs font-medium text-gray-600" htmlFor={`asks-${lead.id}`}>
          {tr("Questions, one per line: edit, remove or add your own (at most {max_letter_questions})", { max_letter_questions: MAX_LETTER_QUESTIONS })}
        </label>
        <textarea id={`asks-${lead.id}`} rows={4} value={asks} onChange={(e) => setAsks(e.target.value)} dir="auto"
          placeholder={tr("Is there a ready design, or should I make it?")}
          className="w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-violet-500" />
        {tooMany && <p className="text-xs text-red-700">{tr("{n} questions: keep at most {max_letter_questions}.", { n: list.length, max_letter_questions: MAX_LETTER_QUESTIONS })}</p>}
        {more.length > 0 && (
          <button type="button" onClick={() => setAsks([...list, ...more].join("\n"))}
            className="inline-flex items-center gap-1 text-xs text-violet-700 hover:underline">
            <Plus className="w-3 h-3" /> {tr("add the other {n} question from the check|add the other {n} questions from the check", { n: more.length })}
          </button>
        )}
      </div>

      <div className="grid gap-2 sm:grid-cols-[auto_1fr] sm:items-center">
        <label className="text-xs font-medium text-gray-600" htmlFor={`lang-${lead.id}`}>{tr("Language")}</label>
        <select id={`lang-${lead.id}`} value={language} onChange={(e) => setLanguage(e.target.value as LetterLanguage)}
          className="px-2 py-1.5 text-sm border border-gray-200 rounded-lg bg-white sm:max-w-xs">
          {LANGUAGES.map((l) => <option key={l.value} value={l.value}>{tr(l.label)}</option>)}
        </select>
        <label className="text-xs font-medium text-gray-600" htmlFor={`note-${lead.id}`}>{tr("About you (optional)")}</label>
        <input id={`note-${lead.id}`} value={note} maxLength={MAX_LETTER_NOTE} onChange={(e) => setNote(e.target.value)} dir="auto"
          placeholder={tr("e.g. I made three similar portfolio sites; can start tomorrow")}
          className="px-3 py-1.5 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-violet-500" />
      </div>

      <button onClick={write} disabled={busy || list.length === 0 || tooMany}
        className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg bg-violet-600 text-white hover:bg-violet-700 disabled:opacity-60">
        {busy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Mail className="w-3.5 h-3.5" />}
        {busy ? tr("Writing… (up to a minute)") : letter ? tr("Write again") : tr("Write the letter")}
      </button>
      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}

      {letter && (
        <div className="space-y-2">
          <p className="text-xs text-gray-400">
            {tr("written {x} · {model}", { x: lead.letterAt ? new Date(lead.letterAt).toLocaleString(locale()) : "", model: letter.model })}
          </p>
          {letter.fallbackFrom && (
            <p className="text-xs text-amber-700">
              {tr("Written by the fallback model: {fallbackFrom} did not answer{x}.", { fallbackFrom: letter.fallbackFrom, x: letter.fallbackReason ? ` (${trServer(letter.fallbackReason)})` : "" })}
            </p>
          )}
          {letter.warnings?.map((w, i) => (
            <p key={i} className="text-xs text-red-700 bg-red-50 rounded-lg px-2 py-1 flex items-center gap-1">
              <AlertTriangle className="w-3.5 h-3.5 shrink-0" /> {trServer(w)}
            </p>
          ))}
          <textarea rows={12} value={text} onChange={(e) => setText(e.target.value)} dir="auto" aria-label={tr("The letter")}
            className="w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-violet-500" />
          <div className="flex flex-wrap items-center gap-2">
            <button type="button" onClick={copy} disabled={!text}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50 disabled:opacity-50">
              {copied ? <Check className="w-3.5 h-3.5 text-emerald-600" /> : <Copy className="w-3.5 h-3.5" />}
              {copied ? tr("Copied") : tr("Copy letter")}
            </button>
            <a href={lead.url} target="_blank" rel="noopener noreferrer"
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg border border-gray-200 text-gray-700 hover:bg-gray-50">
              <ExternalLink className="w-3.5 h-3.5" /> {tr("Open listing")}
            </a>
            <button type="button" onClick={markSent} disabled={sending || !text.trim()}
              title={tr("You sent it on the platform: the order goes to Orders as “Bid sent” with this letter, its questions and a follow-up reminder")}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs rounded-lg bg-emerald-600 text-white hover:bg-emerald-700 disabled:opacity-60">
              {sending ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Send className="rtl:-scale-x-100 w-3.5 h-3.5" />}
              {tr("I sent the letter")}
            </button>
          </div>
          <p className="text-xs text-gray-400">
            {tr("The CRM sends nothing: read the letter, fix what is wrong and paste it into your proposal on {source} yourself, then press “I sent the letter”: the text as it is here goes to the order.", { source: lead.source })}
          </p>
        </div>
      )}
      {recorded && lead.projectId && (
        <p className="text-xs text-emerald-800 bg-emerald-50 rounded-lg px-2 py-1.5 flex flex-wrap items-center gap-1">
          <CheckCircle2 className="w-3.5 h-3.5" /> {tr("Recorded: the order is in Orders as “Bid sent”, with the letter in its journal, the questions to mark answered and a reminder to follow up in 3 days.")}
          <Link href={`/projects/${lead.projectId}`} className="font-medium underline">{tr("Open the order")}</Link>
        </p>
      )}
    </div>
  );
}
