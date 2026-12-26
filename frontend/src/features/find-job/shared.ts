import type { ChanceKind, ContactChannel, ContractKind, Day, EmploymentKind, FitGroup, FreeTime, JobCriteria, JobCriterion, JobLevel, JobSearchSettings, LanguageLevel, LanguageSkill, PayPeriod, SaveJobProfile, VacancyFacts, VacancyStage, VacancyStatus, WorkFormat } from "@/services/vacancies.service";

type Options<T extends string> = [T, string][];
export const DAYS: Options<Day> = [["Sunday", "Sun"], ["Monday", "Mon"], ["Tuesday", "Tue"], ["Wednesday", "Wed"], ["Thursday", "Thu"], ["Friday", "Fri"], ["Saturday", "Sat"]];
export const FORMATS: Options<WorkFormat> = [["Remote", "Remote"], ["Hybrid", "Hybrid"], ["Office", "On site"]];
export const EMPLOYMENT: Options<EmploymentKind> = [["FullTime", "Full time"], ["PartTime", "Part time"], ["Hourly", "Hourly"], ["Project", "Project"]];
export const CONTRACTS: Options<ContractKind> = [["Employee", "Employee"], ["Contractor", "Contractor"]];
export const PERIODS: Options<PayPeriod> = [["Hour", "an hour"], ["Month", "a month"], ["Year", "a year"]];
export const LEVELS: Options<LanguageLevel> = [["None", "None"], ["Basic", "Basic"], ["Intermediate", "Intermediate"], ["Fluent", "Fluent"], ["Native", "Native"]];
export const JOB_LEVELS: Options<JobLevel> = [["Junior", "Junior, no experience"], ["Senior", "Senior, lead"], ["Manager", "Manager, head"]];
export const CHANNELS: Options<ContactChannel> = [["Phone", "Phone"], ["Video", "Video calls"], ["Chat", "Chat"], ["Email", "Email"]];
export const CHANCES: Options<ChanceKind> = [["MyLanguage", "Your native language"], ["Training", "They teach the job"], ["NoExperience", "No experience needed"], ["Writing", "In writing, no calls"], ["MyHours", "Shift in your free hours"], ["MyField", "Experience in your field"]];
export const STATUSES: Options<VacancyStatus> = [
  ["New", "New"], ["Considering", "Considering"], ["Preparing", "Preparing to apply"], ["Applied", "Applied"], ["Waiting", "Waiting for an answer"], ["Interview", "Interview"],
  ["Test", "Test task"], ["Offer", "Offer"], ["Accepted", "Accepted"], ["Refused", "Refused"], ["Skipped", "Not for me"],
];
export const CRITERIA: Options<JobCriterion> = [
  ["Schedule", "Working hours"], ["Format", "Remote or on site"], ["FromMyCountry", "Open to my country"], ["Languages", "Languages"], ["PaidAccess", "No payment from me"], ["OfficeTraining", "No training in the office"],
  ["Salary", "Pay"], ["Occupation", "Profession"], ["Skills", "Skills"], ["Industry", "Industry"], ["Employment", "Kind of employment"], ["Contract", "Employee or contractor"], ["HoursPerWeek", "Hours a week"],
  ["EmployerCountry", "Employer's country"], ["City", "City"], ["Experience", "Experience"], ["Level", "Level in the title"], ["Education", "Degree"], ["Age", "How fresh it is"],
];
export const label = <T extends string>(options: Options<T>, key?: T | null) => options.find(([k]) => k === key)?.[1] ?? "";

export const FIT: Record<FitGroup, { label: string; badge: string }> = {
  Fits: { label: "Fits", badge: "bg-emerald-50 text-emerald-800" },
  Clarify: { label: "To clarify", badge: "bg-amber-100 text-amber-900" },
  No: { label: "Does not fit", badge: "bg-red-50 text-red-800" },
};

/** Closed for others, but one the user applied for goes on. */
export const stageOf = (v: { facts: VacancyFacts; status: VacancyStatus }) =>
  STAGES.find((s) => s.statuses.includes(v.status) && !(v.facts.closed && s.key === "Found"))?.key ?? "Archive";
/** Which vacancies are on the way, and which are over. */
export const STAGES: { key: VacancyStage; label: string; statuses: VacancyStatus[] }[] = [
  { key: "Found", label: "Found", statuses: ["New", "Considering"] },
  { key: "Applied", label: "Applications", statuses: ["Preparing", "Applied", "Waiting", "Interview", "Test", "Offer"] },
  { key: "Archive", label: "Archive", statuses: ["Accepted", "Refused", "Skipped"] },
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
  { name: "Any evening job", enabled: true, search: EMPTY_SEARCH, criteria: { ...EMPTY_CRITERIA, free: [{ days: WEEKDAYS, from: "17:00", to: "23:00" }], rules: { Schedule: { level: "Required", weight: 3 } } } },
  { name: "Weekends", enabled: true, search: EMPTY_SEARCH, criteria: { ...EMPTY_CRITERIA, free: [{ days: ["Friday", "Saturday"], from: "00:00", to: "00:00" }], rules: { Schedule: { level: "Required", weight: 3 } } } },
  { name: "Remote", enabled: true, search: EMPTY_SEARCH, criteria: { ...EMPTY_CRITERIA, formats: ["Remote"], rules: { Format: { level: "Required", weight: 3 }, FromMyCountry: { level: "Required", weight: 3 } } } },
  { name: "", enabled: true, search: EMPTY_SEARCH, criteria: EMPTY_CRITERIA },
];

const number = (n: number) => n.toLocaleString("en-US", { maximumFractionDigits: 2 });
const sign = (currency?: string | null) => (currency === "ILS" ? "₪" : currency ?? "");
/** The pay in words, or null when it is not stated. */
export function pay(f: VacancyFacts) {
  const [from, to] = [f.salaryFrom, f.salaryTo];
  if (from == null && to == null) return null;
  const sum = from != null && to != null && from !== to ? `${number(from)}–${number(to)}` : from != null && to == null ? `from ${number(from)}` : from == null ? `up to ${number(to!)}` : number(from);
  return [sum, sign(f.currency), label(PERIODS, f.salaryPer)].filter(Boolean).join(" ");
}
const days = (list: Day[]) => DAYS.filter(([d]) => list.includes(d)).map(([, name]) => name).join(", ");
/** The hours in the employer's time zone, or null when they are not stated. */
export function hours(f: VacancyFacts) {
  const time = f.workFrom && f.workTo ? `${f.workFrom}–${f.workTo}${f.workTimeZone ? ` (${f.workTimeZone})` : ""}` : "";
  return [f.workDays?.length ? days(f.workDays) : "", time, f.flexibleHours ? "flexible hours" : "", f.hoursPerWeek ? `${number(f.hoursPerWeek)} h a week` : "", f.schedule].filter(Boolean).join(" · ") || null;
}
export const freeTime = (f: FreeTime) => `${days(f.days)} ${f.from === f.to ? "all day" : `${f.from}–${f.to}`}`;
export const languages = (list?: LanguageSkill[] | null) => list == null ? null : list.length === 0 ? "none needed"
  : list.map((l) => `${l.language} (written: ${label(LEVELS, l.written).toLowerCase() || "not stated"}, spoken: ${label(LEVELS, l.spoken).toLowerCase() || "not stated"})`).join(", ");
export const day = (iso?: string | null) => iso ? new Date(iso).toLocaleDateString("en-GB", { day: "numeric", month: "short", year: "numeric" }) : null;
export const moment = (iso: string) => new Date(iso).toLocaleString("en-GB", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
export const today = () => new Date().toLocaleDateString("en-CA");
/** A calendar day some days later, as YYYY-MM-DD. */
export const addDays = (date: string, count: number) => new Date(Date.parse(`${date}T00:00:00Z`) + count * 86_400_000).toISOString().slice(0, 10);
export function saveFile(content: Blob, name: string) {
  const url = URL.createObjectURL(content);
  Object.assign(document.createElement("a"), { href: url, download: name }).click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
