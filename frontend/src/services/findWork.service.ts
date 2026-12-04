import api from "@/lib/axios";

export type JobLeadStatus = "New" | "Interesting" | "Applied" | "Skipped";

export interface JobLead {
  id: string;
  source: string;
  url: string;
  title: string;
  description?: string | null;
  skills?: string | null;
  budgetType: "fixed" | "hourly";
  budgetMin?: number | null;
  budgetMax?: number | null;
  currency: string;
  budgetUsd?: number | null;
  budgetText: string;
  bidCount: number;
  averageBid?: number | null;
  postedAt: string;
  foundAt: string;
  score: number;
  scoreReasons?: string | null;
  status: JobLeadStatus;
  notifiedAt?: string | null;
  projectId?: string | null;
}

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

export interface RunResult { fetched: number; matched: number; added: number; updated: number; notified: number }

export const findWorkService = {
  async list(status?: JobLeadStatus): Promise<JobLead[]> {
    const { data } = await api.get<JobLead[]>("/api/find-work", { params: status ? { status } : undefined });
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
};
