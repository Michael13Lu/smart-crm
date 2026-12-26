import api from "@/lib/axios";

/** Find job: the search for a paid position. Apart from Find work, which looks for orders and freelance projects. */
export type VacancyStatus = "New" | "Considering" | "Preparing" | "Applied" | "Waiting" | "Interview" | "Test" | "Offer" | "Accepted" | "Refused" | "Skipped";
export type Day = "Sunday" | "Monday" | "Tuesday" | "Wednesday" | "Thursday" | "Friday" | "Saturday";
export type WorkFormat = "Remote" | "Hybrid" | "Office";
export type EmploymentKind = "FullTime" | "PartTime" | "Project" | "Hourly";
export type ContractKind = "Employee" | "Contractor";
export type PayPeriod = "Hour" | "Month" | "Year";
export type LanguageLevel = "None" | "Basic" | "Intermediate" | "Fluent" | "Native";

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
  | "Schedule" | "HoursPerWeek" | "Salary" | "Languages" | "Experience" | "Education" | "OfficeTraining" | "PaidAccess" | "Age";
export type CriterionLevel = "Ignore" | "Preferred" | "Required";
export type FitGroup = "Fits" | "Clarify" | "No";

export interface FitCheck { criterion: JobCriterion; level: CriterionLevel; answer: "Yes" | "No" | "Unknown"; detail: string }
export interface Fit { profileId: string; profileName: string; group: FitGroup; score?: number | null; known: number; checks: FitCheck[]; excluded?: string | null }

export interface Vacancy { id: string; facts: VacancyFacts; status: VacancyStatus; addedBy: string; createdAt: string; updatedAt: string; fit?: Fit | null }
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
  hasDegree: boolean;
  maxAgeDays?: number | null;
  notes?: string | null;
  rules: Partial<Record<JobCriterion, { level: CriterionLevel; weight: number }>>;
}
export interface SaveJobProfile { name: string; enabled: boolean; criteria: JobCriteria }
export interface JobProfile extends SaveJobProfile { id: string; updatedAt: string }

const URL = "/api/vacancies";
export const vacanciesService = {
  /** Compared with one profile, or each with the one it suits best. */
  list: async (profileId?: string) => (await api.get<Vacancy[]>(URL, { params: { profileId: profileId || undefined } })).data,
  get: async (id: string) => (await api.get<VacancyDetails>(`${URL}/${id}`)).data,
  create: async (facts: VacancyFacts) => (await api.post<VacancyDetails>(URL, facts)).data,
  update: async (id: string, facts: VacancyFacts) => (await api.put<VacancyDetails>(`${URL}/${id}`, facts)).data,
  setStatus: async (id: string, status: VacancyStatus) => (await api.post<VacancyDetails>(`${URL}/${id}/status`, { status })).data,
  comment: async (id: string, text: string) => (await api.post<VacancyDetails>(`${URL}/${id}/comments`, { text })).data,
  remove: async (id: string) => { await api.delete(`${URL}/${id}`); },
  profiles: async () => (await api.get<JobProfile[]>(`${URL}/profiles`)).data,
  createProfile: async (p: SaveJobProfile) => (await api.post<JobProfile>(`${URL}/profiles`, p)).data,
  updateProfile: async (id: string, p: SaveJobProfile) => (await api.put<JobProfile>(`${URL}/profiles/${id}`, p)).data,
  removeProfile: async (id: string) => { await api.delete(`${URL}/profiles/${id}`); },
};
