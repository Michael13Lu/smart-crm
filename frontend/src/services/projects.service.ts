import api from "@/lib/axios";
import type {
  LogEntryType,
  ProjectDetail,
  ProjectInput,
  ProjectInsights,
  ProjectSummary,
} from "@/types";

export interface EstimateItemInput {
  title: string;
  description?: string;
  hours: number;
  rate?: number;
  sortOrder?: number;
}

export interface LogEntryInput {
  type: LogEntryType;
  date?: string;
  summary: string;
  details?: string;
  hours?: number;
  progressPercent?: number;
}

const base = "/api/projects";

export const projectsService = {
  async getAll(params?: { status?: string; leadId?: string }): Promise<ProjectSummary[]> {
    const { data } = await api.get<ProjectSummary[]>(base, { params });
    return data;
  },

  async getInsights(): Promise<ProjectInsights> {
    const { data } = await api.get<ProjectInsights>(`${base}/insights`);
    return data;
  },

  async getById(id: string): Promise<ProjectDetail> {
    const { data } = await api.get<ProjectDetail>(`${base}/${id}`);
    return data;
  },

  async create(payload: ProjectInput & { title: string }): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(base, payload);
    return data;
  },

  async update(id: string, payload: ProjectInput): Promise<ProjectDetail> {
    const { data } = await api.put<ProjectDetail>(`${base}/${id}`, payload);
    return data;
  },

  async delete(id: string): Promise<void> {
    await api.delete(`${base}/${id}`);
  },

  // Estimate (calculation sheet)
  async addEstimateItem(id: string, item: EstimateItemInput): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(`${base}/${id}/estimate`, item);
    return data;
  },

  async updateEstimateItem(id: string, itemId: string, item: EstimateItemInput): Promise<ProjectDetail> {
    const { data } = await api.put<ProjectDetail>(`${base}/${id}/estimate/${itemId}`, item);
    return data;
  },

  async deleteEstimateItem(id: string, itemId: string): Promise<ProjectDetail> {
    const { data } = await api.delete<ProjectDetail>(`${base}/${id}/estimate/${itemId}`);
    return data;
  },

  async approveEstimate(id: string): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(`${base}/${id}/estimate/approve`);
    return data;
  },

  async reopenEstimate(id: string): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(`${base}/${id}/estimate/reopen`);
    return data;
  },

  // Journal
  async addLogEntry(id: string, entry: LogEntryInput): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(`${base}/${id}/log`, entry);
    return data;
  },

  async deleteLogEntry(id: string, entryId: string): Promise<ProjectDetail> {
    const { data } = await api.delete<ProjectDetail>(`${base}/${id}/log/${entryId}`);
    return data;
  },
};
