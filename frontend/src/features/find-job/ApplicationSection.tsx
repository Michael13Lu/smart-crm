"use client";

import { useState } from "react";
import { Bot, Copy, Download, Pencil, Send } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { vacanciesService, type JobCv, type Vacancy, type VacancyApplication } from "@/services/vacancies.service";
import { FormButtons, LongField, SelectField, TextField } from "./fields";
import { addDays, day, moment, saveFile, STAGES, today } from "./shared";

/** What the user sent to the employer, and when to do the next thing. Smart CRM sends nothing itself. */
export function ApplicationSection({ v, cvs, busy, onSave, onError }: {
  v: Vacancy; cvs: JobCv[]; busy: boolean; onSave: (a: VacancyApplication, applied: boolean) => Promise<boolean>; onError: (e: unknown) => void;
}) {
  useLang();
  const [form, setForm] = useState<"applied" | "edit" | null>(null);
  const [copied, setCopied] = useState<"letter" | "request" | null>(null);
  const copy = (what: "letter" | "request", text: string) => navigator.clipboard.writeText(text).then(() => setCopied(what)).catch(onError);
  const a = v.application;
  const canApply = !a.appliedOn && (STAGES[0].statuses.includes(v.status) || v.status === "Preparing");
  const waiting = ["Applied", "Waiting", "Interview", "Test"].includes(v.status);
  const askNow = waiting && a.followUpOn && a.followUpOn <= today();
  const cv = cvs.find((c) => c.id === a.cvId);

  if (form) return (
    <ApplicationForm busy={busy} cvs={cvs} applied={form === "applied"} onCancel={() => setForm(null)}
      initial={form === "edit" ? a : { ...a, appliedOn: today(), followUpOn: a.followUpOn ?? addDays(today(), 7), via: a.via ?? v.facts.source, contact: a.contact ?? v.facts.contacts }}
      onSave={async (x) => { if (await onSave(x, form === "applied")) setForm(null); }} />
  );

  const rows: [string, string | null | undefined][] = [
    [tr("Sent on"), day(a.appliedOn)], [tr("Sent through"), a.via], [tr("Contact"), a.contact], [tr("Interview"), a.interviewAt ? moment(a.interviewAt) : null], [tr("Place of the interview"), a.interviewPlace],
    [tr("Ask again on"), waiting ? day(a.followUpOn) : null],
  ];
  const known = rows.filter(([, text]) => text);
  return (
    <section className="space-y-3 rounded-lg border border-indigo-100 bg-indigo-50/40 p-3">
      <div className="flex flex-wrap items-center gap-2">
        <h4 className="me-auto text-xs font-semibold text-gray-800">{tr("My application")}</h4>
        {canApply && <button disabled={busy} onClick={() => setForm("applied")} className="inline-flex items-center gap-1 rounded-lg bg-indigo-600 px-3 py-2 text-xs text-white hover:bg-indigo-700 disabled:opacity-60"><Send className="rtl:-scale-x-100 h-3.5 w-3.5" /> {tr("I applied")}</button>}
        <button disabled={busy} onClick={() => setForm("edit")} className="inline-flex items-center gap-1 rounded-lg border border-gray-200 bg-white px-3 py-2 text-xs text-gray-700 hover:bg-gray-50"><Pencil className="h-3.5 w-3.5" /> {canApply ? tr("Prepare") : tr("Edit")}</button>
      </div>
      {known.length === 0 && !a.cvName && !a.letter && <p className="text-xs text-gray-600">{tr("Apply on the job site yourself, then press “I applied”: the day is written down, and in a week you are reminded if there is no answer.")}</p>}
      {(known.length > 0 || a.cvName) && (
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-xs">
          {a.cvName && <div className="contents"><dt className="text-gray-600">{tr("CV")}</dt><dd dir="auto" className="min-w-0 break-words text-gray-900">
            {cv ? <button onClick={() => vacanciesService.cvFile(cv.id).then((b) => saveFile(b, cv.fileName)).catch(onError)} className="inline-flex items-center gap-1 text-indigo-700 underline"><Download className="h-3.5 w-3.5" /> {a.cvName}</button> : tr("{cvName} (deleted)", { cvName: a.cvName })}</dd></div>}
          {known.map(([k, text]) => <div key={k} className="contents"><dt className="text-gray-600">{k}</dt><dd dir="auto" className="min-w-0 whitespace-pre-line break-words text-gray-900">{text}</dd></div>)}
        </dl>
      )}
      {askNow && <p className="flex flex-wrap items-center gap-2 rounded-lg bg-amber-100 px-3 py-2 text-xs text-amber-900">{tr("No answer yet? Write to the employer again.")}
        <button disabled={busy} onClick={() => onSave({ ...a, followUpOn: addDays(today(), 7) }, false)} className="font-medium underline">{tr("Remind me in a week")}</button></p>}
      {canApply && !a.letter && <p className="flex flex-wrap items-center gap-x-2 text-xs text-gray-600"><Bot className="h-3.5 w-3.5" /> {tr("Claude, ChatGPT or Muse can write a draft of the letter here.")}
        <button onClick={() => copy("request", `In Smart CRM, write a cover letter for the vacancy “${v.facts.title}”${v.facts.company ? ` at ${v.facts.company}` : ""} (id ${v.id}). Read it with get_vacancy and my CV with list_cvs, use only facts from the CV, and save the draft with save_application. Then tell me in Russian what the vacancy asks for and my CV lacks.`)} className="text-indigo-700 underline">{copied === "request" ? tr("Copied: paste it in the chat") : tr("Copy a request for the chat")}</button>
        {!cvs.some((c) => c.forAssistants) && <span className="text-amber-800">{tr("First open a CV to assistants in “My CVs”.")}</span>}</p>}
      {a.letter && a.letterBy && !a.appliedOn && <p className="rounded-lg bg-amber-100 px-3 py-2 text-xs text-amber-900">{tr("Draft by {letterBy}. Check every fact before you send it.", { letterBy: a.letterBy })}</p>}
      {a.letter && <div>
        <div className="flex items-center gap-2 text-xs text-gray-600">{tr("Letter")}
          <button onClick={() => copy("letter", a.letter!)} className="inline-flex items-center gap-1 text-indigo-700 underline"><Copy className="h-3.5 w-3.5" /> {copied === "letter" ? tr("Copied") : tr("Copy")}</button></div>
        <p dir="auto" className="mt-1 whitespace-pre-line break-words text-gray-800">{a.letter}</p>
      </div>}
    </section>
  );
}

function ApplicationForm({ initial, cvs, applied, busy, onSave, onCancel }: {
  initial: VacancyApplication; cvs: JobCv[]; applied: boolean; busy: boolean; onSave: (a: VacancyApplication) => void; onCancel: () => void;
}) {
  useLang();
  const [a, setA] = useState(initial);
  const set = (part: Partial<VacancyApplication>) => setA((x) => ({ ...x, ...part }));
  const options: [string, string][] = cvs.map((c) => [c.id, c.name]);
  if (initial.cvId && !cvs.some((c) => c.id === initial.cvId)) options.push([initial.cvId, tr("{cvName} (deleted)", { cvName: initial.cvName })]);
  return (
    <form onSubmit={(e) => { e.preventDefault(); onSave(a); }} className="space-y-3 rounded-lg border border-indigo-200 bg-white p-3">
      <h4 className="text-sm font-medium text-gray-900">{applied ? tr("I applied: what did you send?") : tr("My application")}</h4>
      <div className="grid gap-3 sm:grid-cols-2">
        <SelectField name={tr("CV")} value={a.cvId} options={options} empty={cvs.length ? tr("Not chosen") : tr("None yet: add one in “My CVs”")} onChange={(cvId) => set({ cvId })} />
        <TextField name={tr("Sent through")} value={a.via} onChange={(via) => set({ via })} hint={tr("AllJobs, email, the company's site")} />
        <TextField type="date" name={tr("Sent on")} required={applied} value={a.appliedOn} onChange={(appliedOn) => set({ appliedOn })} />
        <TextField type="date" name={tr("Remind me to ask again on")} value={a.followUpOn} onChange={(followUpOn) => set({ followUpOn })} />
        <LongField rows={2} name={tr("Contact: name, phone, email")} value={a.contact} onChange={(contact) => set({ contact })} />
        <LongField rows={6} name={tr("Letter")} value={a.letter} onChange={(letter) => set({ letter })} />
        {!applied && <>
          <TextField type="datetime-local" name={tr("Interview, Israel time")} value={a.interviewAt} onChange={(interviewAt) => set({ interviewAt })} />
          <TextField name={tr("Place or link of the interview")} value={a.interviewPlace} onChange={(interviewPlace) => set({ interviewPlace })} />
        </>}
      </div>
      <FormButtons busy={busy} onCancel={onCancel} />
    </form>
  );
}
