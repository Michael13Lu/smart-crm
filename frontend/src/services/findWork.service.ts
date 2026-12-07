import api from "@/lib/axios";

export type JobLeadStatus = "New" | "Interesting" | "Applied" | "Skipped";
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
  /** The full text Michael pasted from the listing's page for the order check. */
  fullText?: string | null;
  analysis?: JobAnalysis | null;
  analyzedAt?: string | null;
}

/** "Check the order": a language model's reading of the listing (texts in Russian). */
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
}

/** The user's models for the order check. null model / fallbackModel = the default. */
export interface AnalysisSettings {
  /** The server has its Groq key. */
  configured: boolean;
  model?: string | null;
  useFallback: boolean;
  fallbackModel?: string | null;
  defaultModel: string;
  /** The automatic fallback for the chosen model; null when the key has no other model. */
  defaultFallbackModel?: string | null;
  /** The models the key can use now; empty without a key or when Groq did not answer. */
  models: string[];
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
  async analysisSettings(): Promise<AnalysisSettings> {
    const { data } = await api.get<AnalysisSettings>("/api/find-work/analysis-settings");
    return data;
  },
  /** Empty model or fallbackModel: the default. */
  async saveAnalysisSettings(model: string, useFallback: boolean, fallbackModel: string): Promise<AnalysisSettings> {
    const { data } = await api.put<AnalysisSettings>("/api/find-work/analysis-settings", { model, useFallback, fallbackModel });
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
