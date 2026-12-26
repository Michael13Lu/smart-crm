"use client";

import { useState } from "react";
import { tr, useLang } from "@/lib/i18n";
import type { VacancyFacts } from "@/services/vacancies.service";
import { FormButtons, LanguagesField, ListField, LongField, NumberField, PickMany, Section, SelectField, TextField, YesNoField } from "./fields";
import { CHANNELS, CONTRACTS, DAYS, EMPLOYMENT, FORMATS, PERIODS } from "./shared";

/** Every fact of a vacancy. What is left empty stays "not stated" and is shown as something to clarify. */
export function VacancyForm({ initial, busy, onSave, onCancel }: { initial: VacancyFacts; busy: boolean; onSave: (f: VacancyFacts) => void; onCancel: () => void }) {
  useLang();
  const [f, setF] = useState(initial);
  const set = (part: Partial<VacancyFacts>) => setF((x) => ({ ...x, ...part }));
  return (
    <form onSubmit={(e) => { e.preventDefault(); onSave(f); }} className="space-y-3 rounded-xl border border-indigo-200 bg-white p-4">
      <p className="text-xs text-gray-600">{tr("Only the title is needed. Leave empty what the vacancy does not say: it will be marked “to clarify”.")}</p>
      <Section title={tr("Vacancy")} open>
        <TextField wide required name={tr("Title *")} value={f.title} onChange={(v) => set({ title: v ?? "" })} />
        <TextField wide name={tr("Company")} value={f.company} onChange={(company) => set({ company })} />
        <TextField wide type="url" name={tr("Link")} value={f.url} onChange={(url) => set({ url })} hint="https://" />
        <TextField name={tr("Source")} value={f.source} onChange={(source) => set({ source })} hint={tr("AllJobs")} />
        <TextField type="date" name={tr("Published")} value={f.postedOn} onChange={(postedOn) => set({ postedOn })} />
        <LongField rows={5} name={tr("Text of the vacancy")} value={f.description} onChange={(description) => set({ description })} />
        <LongField rows={5} name={tr("Translation")} value={f.translation} onChange={(translation) => set({ translation })} />
      </Section>
      <Section title={tr("Hours and place")} open>
        <SelectField name={tr("Format")} value={f.format} options={FORMATS} onChange={(format) => set({ format })} />
        <YesNoField name={tr("Open to people in my country")} value={f.fromMyCountry} onChange={(fromMyCountry) => set({ fromMyCountry })} />
        <TextField name={tr("Employer's country")} value={f.employerCountry} onChange={(employerCountry) => set({ employerCountry })} hint={tr("Israel")} />
        <TextField name={tr("City")} value={f.city} onChange={(city) => set({ city })} />
        <PickMany name={tr("Working days")} value={f.workDays ?? []} options={DAYS} onChange={(workDays) => set({ workDays })} />
        <TextField type="time" name={tr("From")} value={f.workFrom} onChange={(workFrom) => set({ workFrom })} />
        <TextField type="time" name={tr("To")} value={f.workTo} onChange={(workTo) => set({ workTo })} />
        <TextField name={tr("Time zone of these hours")} value={f.workTimeZone} onChange={(workTimeZone) => set({ workTimeZone })} hint={tr("Asia/Jerusalem")} />
        <YesNoField name={tr("Flexible hours")} value={f.flexibleHours} onChange={(flexibleHours) => set({ flexibleHours })} />
        <NumberField name={tr("Hours a week")} value={f.hoursPerWeek} onChange={(hoursPerWeek) => set({ hoursPerWeek })} />
        <TextField name={tr("Hours in its own words")} value={f.schedule} onChange={(schedule) => set({ schedule })} />
      </Section>
      <Section title={tr("Pay and terms")}>
        <NumberField name={tr("Pay, from")} value={f.salaryFrom} onChange={(salaryFrom) => set({ salaryFrom })} />
        <NumberField name={tr("Pay, to")} value={f.salaryTo} onChange={(salaryTo) => set({ salaryTo })} />
        <TextField name={tr("Currency")} value={f.currency} onChange={(currency) => set({ currency })} hint={tr("ILS")} />
        <SelectField name={tr("Per")} value={f.salaryPer} options={PERIODS} onChange={(salaryPer) => set({ salaryPer })} />
        <SelectField name={tr("Employment")} value={f.employment} options={EMPLOYMENT} onChange={(employment) => set({ employment })} />
        <SelectField name={tr("Hired as")} value={f.contract} options={CONTRACTS} onChange={(contract) => set({ contract })} />
        <YesNoField name={tr("I have to pay something")} value={f.paidAccess} onChange={(paidAccess) => set({ paidAccess })} />
        <YesNoField name={tr("Training in the office")} value={f.officeTraining} onChange={(officeTraining) => set({ officeTraining })} />
      </Section>
      <Section title={tr("Requirements")}>
        <TextField wide name={tr("Profession")} value={f.occupation} onChange={(occupation) => set({ occupation })} />
        <TextField wide name={tr("Industry")} value={f.industry} onChange={(industry) => set({ industry })} />
        <LongField name={tr("What is asked")} value={f.requirements} onChange={(requirements) => set({ requirements })} />
        <ListField name={tr("Skills, separated by commas")} value={f.skills ?? []} onChange={(skills) => set({ skills: skills.length ? skills : null })} />
        <NumberField name={tr("Years of experience")} value={f.experienceYears} onChange={(experienceYears) => set({ experienceYears })} />
        <TextField name={tr("In the field of")} value={f.experienceIn} onChange={(experienceIn) => set({ experienceIn })} hint="sales" />
        <YesNoField name={tr("Experience is only an advantage")} value={f.experienceOptional} onChange={(experienceOptional) => set({ experienceOptional })} />
        <YesNoField name={tr("They teach the job")} value={f.training} onChange={(training) => set({ training })} />
        <PickMany name={tr("Talks to customers by")} value={f.channels ?? []} options={CHANNELS} onChange={(channels) => set({ channels: channels.length ? channels : null })} />
        <YesNoField name={tr("Degree required")} value={f.degreeRequired} onChange={(degreeRequired) => set({ degreeRequired })} />
        <label className="flex items-center gap-2 self-end pb-2 text-xs text-gray-700 sm:col-span-2">
          <input type="checkbox" checked={f.languages?.length === 0} onChange={(e) => set({ languages: e.target.checked ? [] : null })} /> {tr("It says no language is needed")}
        </label>
        <LanguagesField value={f.languages ?? []} onChange={(languages) => set({ languages: languages.length ? languages : null })} />
      </Section>
      <Section title={tr("My notes")} open={!!(f.nextStep || f.questions || f.warnings || f.contacts || f.deadline)}>
        <TextField wide name={tr("Next step")} value={f.nextStep} onChange={(nextStep) => set({ nextStep })} />
        <TextField type="date" name={tr("When")} value={f.nextStepOn} onChange={(nextStepOn) => set({ nextStepOn })} />
        <TextField type="date" name={tr("Apply before")} value={f.deadline} onChange={(deadline) => set({ deadline })} />
        <LongField name={tr("Questions to the employer")} value={f.questions} onChange={(questions) => set({ questions })} />
        <LongField name={tr("Be careful about")} value={f.warnings} onChange={(warnings) => set({ warnings })} />
        <LongField name={tr("Contacts")} value={f.contacts} onChange={(contacts) => set({ contacts })} />
        <label className="flex items-center gap-2 text-xs text-gray-700 sm:col-span-2"><input type="checkbox" checked={!!f.closed} onChange={(e) => set({ closed: e.target.checked })} /> {tr("No longer open")}</label>
      </Section>
      <FormButtons busy={busy} onCancel={onCancel} />
    </form>
  );
}
