import { locale, msg, tr, ltr } from "@/lib/i18n";
import type { ChanceKind, ContactChannel, ContractKind, Day, EmploymentKind, FitGroup, FreeTime, JobCriteria, JobCriterion, JobLevel, JobSearchSettings, LanguageLevel, LanguageSkill, PayPeriod, SaveJobProfile, VacancyFacts, VacancyStage, VacancyStatus, WorkFormat } from "@/services/vacancies.service";

type Options<T extends string> = [T, string][];
export const DAYS: Options<Day> = [["Sunday", msg("Sun")], ["Monday", msg("Mon")], ["Tuesday", msg("Tue")], ["Wednesday", msg("Wed")], ["Thursday", msg("Thu")], ["Friday", msg("Fri")], ["Saturday", msg("Sat")]];
export const FORMATS: Options<WorkFormat> = [["Remote", msg("Remote")], ["Hybrid", msg("Hybrid")], ["Office", msg("On site")]];
export const EMPLOYMENT: Options<EmploymentKind> = [["FullTime", msg("Full time")], ["PartTime", msg("Part time")], ["Hourly", msg("Hourly")], ["Project", msg("Project")]];
export const CONTRACTS: Options<ContractKind> = [["Employee", msg("Employee")], ["Contractor", msg("Contractor")]];
export const PERIODS: Options<PayPeriod> = [["Hour", msg("an hour")], ["Month", msg("a month")], ["Year", msg("a year")]];
export const LEVELS: Options<LanguageLevel> = [["None", msg("None")], ["Basic", msg("Basic")], ["Intermediate", msg("Intermediate")], ["Fluent", msg("Fluent")], ["Native", msg("Native")]];
export const JOB_LEVELS: Options<JobLevel> = [["Junior", msg("Junior, no experience")], ["Senior", msg("Senior, lead")], ["Manager", msg("Manager, head")]];
export const CHANNELS: Options<ContactChannel> = [["Phone", msg("Phone")], ["Video", msg("Video calls")], ["Chat", msg("Chat")], ["Email", msg("Email")]];
export const CHANCES: Options<ChanceKind> = [["MyLanguage", msg("Your native language")], ["Training", msg("They teach the job")], ["NoExperience", msg("No experience needed")], ["Writing", msg("In writing, no calls")], ["MyHours", msg("Shift in your free hours")], ["MyField", msg("Experience in your field")]];
export const STATUSES: Options<VacancyStatus> = [
  ["New", msg("New")], ["Considering", msg("Considering")], ["Preparing", msg("Preparing to apply")], ["Applied", msg("Applied")], ["Waiting", msg("Waiting for an answer")], ["Interview", msg("Interview")],
  ["Test", msg("Test task")], ["Offer", msg("Offer")], ["Accepted", msg("Accepted")], ["Refused", msg("Refused")], ["Skipped", msg("Not for me")],
];
export const CRITERIA: Options<JobCriterion> = [
  ["Schedule", msg("Working hours")], ["Format", msg("Remote or on site")], ["FromMyCountry", msg("Open to my country")], ["Languages", msg("Languages")], ["PaidAccess", msg("No payment from me")], ["OfficeTraining", msg("No training in the office")],
  ["Salary", msg("Pay")], ["Occupation", msg("Profession")], ["Skills", msg("Skills")], ["Industry", msg("Industry")], ["Employment", msg("Kind of employment")], ["Contract", msg("Employee or contractor")], ["HoursPerWeek", msg("Hours a week")],
  ["EmployerCountry", msg("Employer's country")], ["City", msg("City")], ["Experience", msg("Experience")], ["Level", msg("Level in the title")], ["Education", msg("Degree")], ["Age", msg("How fresh it is")],
];
export const label = <T extends string>(options: Options<T>, key?: T | null) => tr(options.find(([k]) => k === key)?.[1] ?? "");

export const FIT: Record<FitGroup, { label: string; badge: string }> = {
  Fits: { label: msg("Fits"), badge: "bg-emerald-50 text-emerald-800" },
  Clarify: { label: msg("To clarify"), badge: "bg-amber-100 text-amber-900" },
  No: { label: msg("Does not fit"), badge: "bg-red-50 text-red-800" },
};

/** Closed for others, but one the user applied for goes on. */
export const stageOf = (v: { facts: VacancyFacts; status: VacancyStatus }) =>
  STAGES.find((s) => s.statuses.includes(v.status) && !(v.facts.closed && s.key === "Found"))?.key ?? "Archive";
/** Which vacancies are on the way, and which are over. */
export const STAGES: { key: VacancyStage; label: string; statuses: VacancyStatus[] }[] = [
  { key: "Found", label: msg("Found"), statuses: ["New", "Considering"] },
  { key: "Applied", label: msg("Applications"), statuses: ["Preparing", "Applied", "Waiting", "Interview", "Test", "Offer"] },
  { key: "Archive", label: msg("Archive"), statuses: ["Accepted", "Refused", "Skipped"] },
];

export const EMPTY_FACTS: VacancyFacts = { title: "", closed: false };
export const EMPTY_CRITERIA: JobCriteria = {
  timeZone: "Asia/Jerusalem", country: "Israel", free: [], occupations: [], industries: [], skills: [], excludeWords: [], employment: [], contracts: [], formats: [],
  employerCountries: [], cities: [], salaryCurrency: "ILS", salaryPer: "Hour", languages: [], experience: [], levels: [], chances: CHANCES.map(([k]) => k), skipLikelyOnSite: true, hasDegree: false, rules: {},
};
export const EMPTY_SEARCH: JobSearchSettings = { auto: false, times: ["08:00"], days: [], notify: true, saveAll: true, includeClarify: true, read: true, maxNew: 10, sources: [], webQueries: [] };
const WEEKDAYS: Day[] = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday"];
/** Starting points for a new profile; everything can be changed. */
export const TEMPLATES: SaveJobProfile[] = [
  { name: msg("Any evening job"), enabled: true, search: EMPTY_SEARCH, criteria: { ...EMPTY_CRITERIA, free: [{ days: WEEKDAYS, from: "17:00", to: "23:00" }], rules: { Schedule: { level: "Required", weight: 3 } } } },
  { name: msg("Weekends"), enabled: true, search: EMPTY_SEARCH, criteria: { ...EMPTY_CRITERIA, free: [{ days: ["Friday", "Saturday"], from: "00:00", to: "00:00" }], rules: { Schedule: { level: "Required", weight: 3 } } } },
  { name: msg("Remote"), enabled: true, search: EMPTY_SEARCH, criteria: { ...EMPTY_CRITERIA, formats: ["Remote"], rules: { Format: { level: "Required", weight: 3 }, FromMyCountry: { level: "Required", weight: 3 } } } },
  { name: "", enabled: true, search: EMPTY_SEARCH, criteria: EMPTY_CRITERIA },
];

const number = (n: number) => n.toLocaleString(locale("en-US"), { maximumFractionDigits: 2 });
const sign = (currency?: string | null) => (currency === "ILS" ? "₪" : currency ?? "");
/** The pay in words, or null when it is not stated. */
export function pay(f: VacancyFacts) {
  const [from, to] = [f.salaryFrom, f.salaryTo];
  if (from == null && to == null) return null;
  const sum = from != null && to != null && from !== to ? ltr(`${number(from)}–${number(to)}`) : from != null && to == null ? tr("from {x}", { x: number(from) }) : from == null ? tr("up to {x}", { x: number(to!) }) : number(from);
  return [sum, sign(f.currency), label(PERIODS, f.salaryPer)].filter(Boolean).join(" ");
}
const days = (list: Day[]) => DAYS.filter(([d]) => list.includes(d)).map(([, name]) => tr(name)).join(", ");
/** The hours in the employer's time zone, or null when they are not stated. */
export function hours(f: VacancyFacts) {
  const time = f.workFrom && f.workTo ? `${ltr(`${f.workFrom}–${f.workTo}`)}${f.workTimeZone ? ` (${f.workTimeZone})` : ""}` : "";
  return [f.workDays?.length ? days(f.workDays) : "", time, f.flexibleHours ? tr("flexible hours") : "", f.hoursPerWeek ? tr("{x} h a week", { x: number(f.hoursPerWeek) }) : "", f.schedule].filter(Boolean).join(" · ") || null;
}
export const freeTime = (f: FreeTime) => `${days(f.days)} ${f.from === f.to ? tr("all day") : ltr(`${f.from}–${f.to}`)}`;
export const languages = (list?: LanguageSkill[] | null) => list == null ? null : list.length === 0 ? tr("none needed")
  : list.map((l) => tr("{language} (written: {written}, spoken: {spoken})", { language: tr(l.language), written: label(LEVELS, l.written).toLowerCase() || tr("not stated"), spoken: label(LEVELS, l.spoken).toLowerCase() || tr("not stated") })).join(", ");
export const day = (iso?: string | null) => iso ? new Date(iso).toLocaleDateString(locale(), { day: "numeric", month: "short", year: "numeric" }) : null;
export const moment = (iso: string) => new Date(iso).toLocaleString(locale(), { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
export const today = () => new Date().toLocaleDateString("en-CA");
/** A calendar day some days later, as YYYY-MM-DD. */
export const addDays = (date: string, count: number) => new Date(Date.parse(`${date}T00:00:00Z`) + count * 86_400_000).toISOString().slice(0, 10);
export function saveFile(content: Blob, name: string) {
  const url = URL.createObjectURL(content);
  Object.assign(document.createElement("a"), { href: url, download: name }).click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
