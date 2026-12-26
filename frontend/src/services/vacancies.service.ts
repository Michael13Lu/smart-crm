import api from "@/lib/axios";

/** Find job: the search for a paid position. Apart from Find work, which looks for orders and freelance projects. */
export type VacancyStatus = "New" | "Considering" | "Preparing" | "Applied" | "Waiting" | "Interview" | "Test" | "Offer" | "Accepted" | "Refused" | "Skipped";
export type Day = "Sunday" | "Monday" | "Tuesday" | "Wednesday" | "Thursday" | "Friday" | "Saturday";
export type WorkFormat = "Remote" | "Hybrid" | "Office";
export type EmploymentKind = "FullTime" | "PartTime" | "Project" | "Hourly";
export type ContractKind = "Employee" | "Contractor";
export type PayPeriod = "Hour" | "Month" | "Year";
export type LanguageLevel = "None" | "Basic" | "Intermediate" | "Fluent" | "Native";

/** A level the title of a vacancy names. */
export type JobLevel = "Junior" | "Senior" | "Manager";
export type ContactChannel = "Phone" | "Video" | "Chat" | "Email";
/** What gives the user an advantage over other applicants. */
export type ChanceKind = "MyLanguage" | "Training" | "NoExperience" | "Writing" | "MyHours" | "MyField";

export interface LanguageSkill { language: string; written?: LanguageLevel | null; spoken?: LanguageLevel | null }

/** What the vacancy states; anything missing is not stated. */
export interface VacancyFacts {
  title: string;
  company?: string | null;
  url?: string | null;
  source?: string | null;
  contacts?: string | null;
  description?: string | null;
  translation?: string | null;
  occupation?: string | null;
  industry?: string | null;
  requirements?: string | null;
  skills?: string[] | null;
  employment?: EmploymentKind | null;
  contract?: ContractKind | null;
  format?: WorkFormat | null;
  employerCountry?: string | null;
  city?: string | null;
  fromMyCountry?: boolean | null;
  schedule?: string | null;
  flexibleHours?: boolean | null;
  workDays?: Day[] | null;
  workFrom?: string | null;
  workTo?: string | null;
  workTimeZone?: string | null;
  hoursPerWeek?: number | null;
  salaryFrom?: number | null;
  salaryTo?: number | null;
  currency?: string | null;
  salaryPer?: PayPeriod | null;
  languages?: LanguageSkill[] | null;
  experienceYears?: number | null;
  /** The field these years are asked in. */
  experienceIn?: string | null;
  experienceOptional?: boolean | null;
  /** New workers are taught the job. */
  training?: boolean | null;
  channels?: ContactChannel[] | null;
  degreeRequired?: boolean | null;
  officeTraining?: boolean | null;
  paidAccess?: boolean | null;
  warnings?: string | null;
  questions?: string | null;
  postedOn?: string | null;
  checkedOn?: string | null;
  deadline?: string | null;
  closed?: boolean;
  nextStep?: string | null;
  nextStepOn?: string | null;
}

export type JobCriterion = "Occupation" | "Industry" | "Skills" | "Employment" | "Contract" | "Format" | "EmployerCountry" | "FromMyCountry" | "City"
  | "Schedule" | "HoursPerWeek" | "Salary" | "Languages" | "Experience" | "Education" | "OfficeTraining" | "PaidAccess" | "Age" | "Level";
export type CriterionLevel = "Ignore" | "Preferred" | "Required";
export type FitGroup = "Fits" | "Clarify" | "No";

export interface FitCheck { criterion: JobCriterion; level: CriterionLevel; answer: "Yes" | "No" | "Unknown"; detail: string }
export interface Fit { profileId: string; profileName: string; group: FitGroup; score?: number | null; known: number; checks: FitCheck[]; excluded?: string | null; recommended: boolean; chances: ChanceKind[] }

/** What the user sent to the employer. The interview is the clock time in Israel. */
export interface VacancyApplication {
  appliedOn?: string | null; via?: string | null; cvId?: string | null; cvName?: string | null; letter?: string | null; letterBy?: string | null; contact?: string | null;
  interviewAt?: string | null; interviewPlace?: string | null; followUpOn?: string | null;
}
export interface JobCv { id: string; name: string; fileName: string; size: number; createdAt: string; usedIn: number; forAssistants: boolean }
/** What a language model read in the text: the facts it found with the words of the vacancy ("" = written by the model or worked out). */
export interface VacancyReading { at?: string | null; by?: string | null; quotes: Partial<Record<keyof VacancyFacts, string>>; leftOut?: string[]; tries: number; problem?: string | null }
export interface AnalysisPoint { text: string; quote: string }
/** Strong and weak sides in a language model's opinion; no "at" = not analyzed yet. */
export interface VacancyAnalysis {
  at?: string | null; by?: string | null; profile?: string | null; summary?: string | null; advice?: string | null;
  strengths: AnalysisPoint[]; weaknesses: AnalysisPoint[]; missing: string[]; myStrengths: string[]; myGaps: string[]; notInProfile?: string[]; risks: string[]; leftOut: number;
}
export interface Vacancy { analysis: VacancyAnalysis; verdict?: "apply" | "careful" | "skip" | null; reading: VacancyReading; readWanted: boolean; id: string; facts: VacancyFacts; status: VacancyStatus; application: VacancyApplication; addedBy: string; createdAt: string; updatedAt: string; fit?: Fit | null }
export interface VacancyEvent { id: string; kind: "Added" | "Status" | "Changed" | "Comment"; text: string; author: string; byUser: boolean; createdAt: string }
export interface VacancyDetails { vacancy: Vacancy; fits: Fit[]; history: VacancyEvent[] }

export interface FreeTime { days: Day[]; from: string; to: string }
export interface JobCriteria {
  timeZone: string;
  country: string;
  free: FreeTime[];
  occupations: string[];
  industries: string[];
  skills: string[];
  excludeWords: string[];
  employment: EmploymentKind[];
  contracts: ContractKind[];
  formats: WorkFormat[];
  employerCountries: string[];
  cities: string[];
  hoursMin?: number | null;
  hoursMax?: number | null;
  salaryMin?: number | null;
  salaryCurrency: string;
  salaryPer: PayPeriod;
  languages: LanguageSkill[];
  experienceYears?: number | null;
  /** The same by fields; the names of one field are separated by commas. */
  experience: { field: string; years: number }[];
  levels: JobLevel[];
  chances: ChanceKind[];
  /** A city and not a word about working from home: likely an office, not for the short list. */
  skipLikelyOnSite: boolean;
  hasDegree: boolean;
  maxAgeDays?: number | null;
  notes?: string | null;
  rules: Partial<Record<JobCriterion, { level: CriterionLevel; weight: number }>>;
}
/** How Smart CRM itself searches with a profile. No days = every day, no sources = all. */
export interface JobSearchSettings { auto: boolean; times: string[]; days: Day[]; notify: boolean; saveAll: boolean; includeClarify: boolean; read: boolean; maxNew: number; sources: string[]; webQueries: string[] }
export interface SaveJobProfile { name: string; enabled: boolean; criteria: JobCriteria; search: JobSearchSettings }
export interface JobProfile extends SaveJobProfile { id: string; updatedAt: string; lastSearchAt?: string | null; nextSearchAt?: string | null }

export interface JobSearchRun {
  id: string; profileId: string; profileName: string; manual: boolean; startedAt: string;
  report: { sources: { source: string; found: number; note?: string | null; error?: string | null }[]; checked: number; notFitting: number; alreadySaved: number; added: number; leftOut: number; old: number; read: number; readNotFitting: number; notified: boolean };
}
export interface VacancySources { sources: { name: string; about: string; url?: string | null }[]; mailConnected: boolean; mailBoards: string[]; telegramLinked: boolean; readerReady: boolean; webReady: boolean; webSites: string[] }

export type VacancyStage = "Found" | "Applied" | "Archive";
/** What the user chose above the list; empty = any. */
export interface VacancyFilter {
  words: string; sources: string[]; formats: WorkFormat[]; employment: EmploymentKind[]; groups: FitGroup[]; recommended: boolean; city: string; days?: number | null;
  payFrom?: number | null; currency: string; per: PayPeriod; experienceMax?: number | null; myHours: boolean; myLanguages: boolean; myCountry: boolean;
  /** Also those that do not state what is filtered by. */
  unstated: boolean; sort: "Newest" | "BestFit" | "Pay";
}
/** open = a vacancy a link leads to: it comes first, whatever the filter. */
export interface FindVacancies { filter: VacancyFilter; stage?: VacancyStage; profileId?: string; open?: string; take: number }
export interface VacancyPage {
  stage: VacancyStage; total: number; vacancies: Vacancy[]; stages: Partial<Record<VacancyStage, number>>; groups: Partial<Record<FitGroup, number>>;
  sources: { name: string; count: number }[]; cities: string[]; waiting: number; keepDays: number; recommended: number;
}

const URL = "/api/vacancies";
export const vacanciesService = {
  /** A page of the list. Compared with one profile, or each with the one it suits best. */
  find: async (r: FindVacancies) => (await api.post<VacancyPage>(`${URL}/find`, r)).data,
  /** 0 = never delete. */
  setKeepDays: async (days: number) => { await api.put(`${URL}/keep-days`, { days }); },
  get: async (id: string) => (await api.get<VacancyDetails>(`${URL}/${id}`)).data,
  create: async (facts: VacancyFacts) => (await api.post<VacancyDetails>(URL, facts)).data,
  update: async (id: string, facts: VacancyFacts) => (await api.put<VacancyDetails>(`${URL}/${id}`, facts)).data,
  setStatus: async (id: string, status: VacancyStatus) => (await api.post<VacancyDetails>(`${URL}/${id}/status`, { status })).data,
  /** A language model translates it and fills in what the text states. */
  read: async (id: string) => (await api.post<VacancyDetails>(`${URL}/${id}/read`, {}, { timeout: 200_000 })).data,
  analyze: async (id: string) => (await api.post<VacancyDetails>(`${URL}/${id}/analyze`, {}, { timeout: 200_000 })).data,
  /** Those of them that are not read yet, in the background. */
  readAll: async (ids: string[]) => (await api.post<{ waiting: number }>(`${URL}/read-all`, { ids })).data,
  comment: async (id: string, text: string) => (await api.post<VacancyDetails>(`${URL}/${id}/comments`, { text })).data,
  remove: async (id: string) => { await api.delete(`${URL}/${id}`); },
  /** applied = the user has just sent it: the status changes too. */
  saveApplication: async (id: string, application: VacancyApplication, applied: boolean) => (await api.put<VacancyDetails>(`${URL}/${id}/application`, { application, applied })).data,
  cvs: async () => (await api.get<JobCv[]>(`${URL}/cvs`)).data,
  addCv: async (name: string, file: File) => {
    const form = new FormData();
    form.append("name", name);
    form.append("file", file);
    return (await api.post<JobCv>(`${URL}/cvs`, form, { headers: { "Content-Type": "multipart/form-data" } })).data;
  },
  /** Only what is given changes; an empty text = read it from the file again. */
  saveCv: async (id: string, part: { name?: string; text?: string; forAssistants?: boolean }) => { await api.put(`${URL}/cvs/${id}`, part); },
  cvText: async (id: string) => (await api.get<{ text?: string | null }>(`${URL}/cvs/${id}/text`)).data.text ?? "",
  cvFile: async (id: string) => (await api.get<Blob>(`${URL}/cvs/${id}/file`, { responseType: "blob" })).data,
  removeCv: async (id: string) => { await api.delete(`${URL}/cvs/${id}`); },
  profiles: async () => (await api.get<JobProfile[]>(`${URL}/profiles`)).data,
  createProfile: async (p: SaveJobProfile) => (await api.post<JobProfile>(`${URL}/profiles`, p)).data,
  updateProfile: async (id: string, p: SaveJobProfile) => (await api.put<JobProfile>(`${URL}/profiles/${id}`, p)).data,
  search: async (profileId: string) => (await api.post<JobSearchRun>(`${URL}/profiles/${profileId}/search`, {}, { timeout: 180_000 })).data,
  searches: async () => (await api.get<JobSearchRun[]>(`${URL}/searches`)).data,
  sources: async () => (await api.get<VacancySources>(`${URL}/sources`)).data,
  removeProfile: async (id: string) => { await api.delete(`${URL}/profiles/${id}`); },
};
