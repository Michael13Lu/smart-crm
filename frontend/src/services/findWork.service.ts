import api from "@/lib/axios";

export type JobLeadStatus = "New" | "Interesting" | "Applied" | "Skipped";
/** What the platform shows now for a listing the user follows: Removed takes the bids with it. */
export type ListingState = "Open" | "Closed" | "Removed";
/** Order of the list: found = newest found first (default), posted, score, bids = fewest first, budget. */
export type JobLeadSort = "found" | "posted" | "score" | "bids" | "budget";

export interface JobLead {
  id: string;
  source: string;
  url: string;
  title: string;
  description?: string | null;
  skills?: string | null;
  /** monthly: a job board opening's pay (a yearly salary is shown per month). */
  budgetType: "fixed" | "hourly" | "monthly";
  budgetMin?: number | null;
  budgetMax?: number | null;
  currency: string;
  budgetUsd?: number | null;
  budgetText: string;
  /** null: the platform does not show bids (job boards). */
  bidCount: number | null;
  averageBid?: number | null;
  postedAt: string;
  foundAt: string;
  score: number;
  scoreReasons?: string | null;
  status: JobLeadStatus;
  notifiedAt?: string | null;
  projectId?: string | null;
  /** The full text the user pasted from the listing's page for the order check. */
  fullText?: string | null;
  analysis?: JobAnalysis | null;
  analyzedAt?: string | null;
  /** True when description is the whole listing text (the platform's API or a feed), false when it is only the start (an email). */
  descriptionIsFull?: boolean;
  /** The last letter to the client with questions, drafted by a model; the user sends it on the platform. */
  letter?: ClientLetter | null;
  letterAt?: string | null;
  /** Null: not checked (not followed, or the platform cannot be asked about single listings). */
  listingState?: ListingState | null;
  listingChangedAt?: string | null;
}

/** "auto": the language the listing is written in. */
export type LetterLanguage = "auto" | "en" | "ru" | "he";

export interface ClientLetter {
  text: string;
  language: LetterLanguage;
  model: string;
  provider?: string | null;
  fallbackFrom?: string | null;
  fallbackReason?: string | null;
  /** Contacts or links found in the text: platforms ban them before a contract. */
  warnings?: string[] | null;
  /** The questions the letter asks: they go to the order when the letter is marked as sent. */
  questions?: string[] | null;
}

export const MAX_LETTER_QUESTIONS = 8;
/** A first letter asks only the main questions; the rest can be added with one click. */
export const DEFAULT_LETTER_QUESTIONS = 3;
export const MAX_LETTER_NOTE = 1000;

/** What a similar finished result looks like, and a web search to see real ones. */
export interface JobExample {
  title: string;
  search: string;
}

/**
 * "Check the order": a language model's reading of the listing (texts in the user's chosen language). The model gives
 * the facts; the scores and the verdict are counted by the CRM from them.
 */
export interface JobAnalysis {
  /** take = worth applying, careful = only with conditions, skip = not worth it. */
  verdict: "take" | "careful" | "skip";
  /** 0–100: can the work be done well for this budget and time. */
  realism: number;
  /** 0–100: how likely a dispute with the client is. */
  conflictRisk: number;
  summary: string;
  fairPrice: string;
  scope: string[];
  redFlags: string[];
  hiddenRequirements: string[];
  advice: string;
  /** The model that answered. */
  model: string;
  /** The chosen model, when it could not answer and the fallback did. */
  fallbackFrom?: string | null;
  fallbackReason?: string | null;
  /** The fair price against the client's budget, compared by the CRM (null: unknown or other currency). */
  budgetFit?: "within" | "above" | "below" | null;
  /** By how many percent the fair price is above or below the budget. */
  budgetGap?: number | null;
  /** "groq" or "gemini". */
  provider?: string | null;
  /** "ru", "en" or "he". */
  language?: string | null;
  /** The task explained for the developer. */
  brief?: string | null;
  stack?: string[] | null;
  level?: "junior" | "middle" | "senior" | null;
  levelReason?: string | null;
  hoursMin?: number | null;
  hoursMax?: number | null;
  /** What a fixed budget pays per hour at the estimate, counted by the CRM. */
  effectiveRate?: string | null;
  examples?: JobExample[] | null;
  /** What to ask the client before bidding. */
  questions?: string[] | null;
  /** The risks that make up the conflict risk, each with its points. */
  riskFactors?: string[] | null;
}

/** A provider of models for the order check. */
export interface AnalysisProvider {
  id: string;
  name: string;
  /** The server has this provider's key. */
  configured: boolean;
  keyVariable: string;
  defaultModel: string;
  /** The models the key can use now; empty without a key or when the provider did not answer. */
  models: string[];
}

export type AnalysisLanguage = "ru" | "en" | "he";

/** The user's models for the order check. null model / fallbackModel = the default. */
export interface AnalysisSettings {
  /** The chosen provider has its key on the server. */
  configured: boolean;
  model?: string | null;
  useFallback: boolean;
  fallbackModel?: string | null;
  defaultModel: string;
  /** The automatic fallback for the chosen model; null when the key has no other model. */
  defaultFallbackModel?: string | null;
  /** The models the key can use now; empty without a key or when the provider did not answer. */
  models: string[];
  /** The main model's provider. */
  provider: string;
  /** The fallback model's provider (when a fallback model is chosen). */
  fallbackProvider?: string | null;
  /** The automatic fallback's provider. */
  defaultFallbackProvider?: string | null;
  language: AnalysisLanguage;
  providers: AnalysisProvider[];
}

export interface SaveAnalysisSettings {
  provider: string;
  /** Empty: the provider's default. */
  model: string;
  useFallback: boolean;
  /** Empty: the main model's provider. */
  fallbackProvider: string;
  /** Empty: chosen automatically. */
  fallbackModel: string;
  language: AnalysisLanguage;
}

/** The longest full text the server accepts. */
export const MAX_FULL_TEXT = 15000;

export interface FindWorkSettings {
  enabled: boolean;
  skills: string;
  keywords: string;
  stopWords: string;
  minBudgetUsd: number;
  minHourlyUsd: number;
  maxBids: number;
  maxAgeHours: number;
  notifyTelegram: boolean;
  notifyMinScore: number;
  lastRunAt?: string | null;
  lastRunSummary?: string | null;
  lastError?: string | null;
}

/** The user's own job-alert mailbox. The app password is never sent back, only whether one is saved. */
export interface JobMailbox {
  connected: boolean;
  address?: string | null;
  enabled: boolean;
  hasPassword: boolean;
  /** The server has its encryption key: a mailbox can be connected. */
  serverReady: boolean;
  lastCheckedAt?: string | null;
  lastResult?: string | null;
  lastError?: string | null;
}

export interface RunResult { fetched: number; matched: number; added: number; updated: number; notified: number }

export const findWorkService = {
  /** search: every word must appear in the title, description or skills. source: one platform only. */
  async list(status?: JobLeadStatus, search?: string, sort?: JobLeadSort, source?: string): Promise<JobLead[]> {
    const params: Record<string, string> = {};
    if (status) params.status = status;
    if (source) params.source = source;
    if (search?.trim()) params.search = search.trim();
    if (sort && sort !== "found") params.sort = sort;
    const { data } = await api.get<JobLead[]>("/api/find-work", { params });
    return data;
  },
  /** Platforms that have listings. */
  async sources(): Promise<string[]> {
    const { data } = await api.get<string[]>("/api/find-work/sources");
    return data;
  },
  async setStatus(id: string, status: JobLeadStatus): Promise<JobLead> {
    const { data } = await api.patch<JobLead>(`/api/find-work/${id}`, { status });
    return data;
  },
  async createOrder(id: string): Promise<JobLead> {
    const { data } = await api.post<JobLead>(`/api/find-work/${id}/order`);
    return data;
  },
  /** Asks the model to read the listing. fullText: the text from the platform page; empty uses the saved one. */
  async analyze(id: string, fullText: string): Promise<JobLead> {
    const { data } = await api.post<JobLead>(`/api/find-work/${id}/analyze`, { fullText }, { timeout: 120000 });
    return data;
  },
  /** Asks the model to draft a first message to the client with these questions; nothing is sent. */
  async writeLetter(id: string, request: { questions: string[]; language: LetterLanguage; note?: string | null }): Promise<JobLead> {
    const { data } = await api.post<JobLead>(`/api/find-work/${id}/letter`, request, { timeout: 120000 });
    return data;
  },
  /** Records that the user sent the letter on the platform: the order moves to "Bid sent". text: the letter as sent. */
  async letterSent(id: string, text: string): Promise<JobLead> {
    const { data } = await api.post<JobLead>(`/api/find-work/${id}/letter/sent`, { text });
    return data;
  },
  async analysisSettings(): Promise<AnalysisSettings> {
    const { data } = await api.get<AnalysisSettings>("/api/find-work/analysis-settings");
    return data;
  },
  async saveAnalysisSettings(settings: SaveAnalysisSettings): Promise<AnalysisSettings> {
    const { data } = await api.put<AnalysisSettings>("/api/find-work/analysis-settings", settings);
    return data;
  },
  async run(): Promise<RunResult> {
    const { data } = await api.post<RunResult>("/api/find-work/run");
    return data;
  },
  async settings(): Promise<FindWorkSettings> {
    const { data } = await api.get<FindWorkSettings>("/api/find-work/settings");
    return data;
  },
  async saveSettings(s: FindWorkSettings): Promise<FindWorkSettings> {
    const { data } = await api.put<FindWorkSettings>("/api/find-work/settings", s);
    return data;
  },
  async mailbox(): Promise<JobMailbox> {
    const { data } = await api.get<JobMailbox>("/api/find-work/mailbox");
    return data;
  },
  /** appPassword: empty keeps the saved one. */
  async saveMailbox(address: string, appPassword: string, enabled: boolean): Promise<JobMailbox> {
    const { data } = await api.put<JobMailbox>("/api/find-work/mailbox", { address, appPassword, enabled });
    return data;
  },
  /** Reads the mailbox now (together with the user's search). */
  async checkMailbox(): Promise<JobMailbox> {
    const { data } = await api.post<JobMailbox>("/api/find-work/mailbox/check");
    return data;
  },
  async deleteMailbox(): Promise<void> {
    await api.delete("/api/find-work/mailbox");
  },
};
