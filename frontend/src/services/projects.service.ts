import api from "@/lib/axios";
import type {
  Agenda,
  LogEntryType,
  ProjectDetail,
  ProjectInput,
  ProjectInsights,
  ProjectStatus,
  ProjectSummary,
  QuestionStatus,
  Reminder,
  ResourceKind,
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

export interface NotesInput {
  nextAction?: string;
  retrospective?: string;
  progressPercent?: number;
  nextContactAt?: string;
  clearNextContact?: boolean;
}

export interface PaymentInput {
  amount: number;
  date?: string;
  note?: string;
  isPrepayment?: boolean;
  isFinal?: boolean;
}

const base = "/api/projects";

export const projectsService = {
  async getAll(params?: { status?: string; leadId?: string; search?: string }): Promise<ProjectSummary[]> {
    const { data } = await api.get<ProjectSummary[]>(base, { params });
    return data;
  },

  async getInsights(): Promise<ProjectInsights> {
    const { data } = await api.get<ProjectInsights>(`${base}/insights`);
    return data;
  },

  /** "What to do now" until the end of the user's local day. */
  async getAgenda(): Promise<Agenda> {
    const end = new Date();
    end.setHours(23, 59, 59, 999);
    const { data } = await api.get<Agenda>(`${base}/agenda`, { params: { until: end.toISOString() } });
    return data;
  },

  async getById(id: string): Promise<ProjectDetail> {
    const { data } = await api.get<ProjectDetail>(`${base}/${id}`);
    return data;
  },

  async create(payload: ProjectInput): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(base, payload);
    return data;
  },

  /** Replaces all editable card fields. */
  async save(id: string, payload: ProjectInput): Promise<ProjectDetail> {
    const { data } = await api.put<ProjectDetail>(`${base}/${id}`, payload);
    return data;
  },

  async setStatus(id: string, status: ProjectStatus): Promise<ProjectDetail> {
    const { data } = await api.patch<ProjectDetail>(`${base}/${id}/status`, { status });
    return data;
  },

  async updateNotes(id: string, notes: NotesInput): Promise<ProjectDetail> {
    const { data } = await api.patch<ProjectDetail>(`${base}/${id}/notes`, notes);
    return data;
  },

  async delete(id: string): Promise<void> {
    await api.delete(`${base}/${id}`);
  },

  async addPayment(id: string, payment: PaymentInput): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(`${base}/${id}/payments`, payment);
    return data;
  },

  // Questions to the client
  async addQuestion(id: string, text: string): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(`${base}/${id}/questions`, { text });
    return data;
  },

  async updateQuestion(id: string, questionId: string, body: { text?: string; status?: QuestionStatus; answer?: string }): Promise<ProjectDetail> {
    const { data } = await api.put<ProjectDetail>(`${base}/${id}/questions/${questionId}`, body);
    return data;
  },

  async deleteQuestion(id: string, questionId: string): Promise<ProjectDetail> {
    const { data } = await api.delete<ProjectDetail>(`${base}/${id}/questions/${questionId}`);
    return data;
  },

  // Resources (links; never secrets)
  async addResource(id: string, body: { kind: ResourceKind; title: string; url?: string; note?: string }): Promise<ProjectDetail> {
    const { data } = await api.post<ProjectDetail>(`${base}/${id}/resources`, body);
    return data;
  },

  async deleteResource(id: string, resourceId: string): Promise<ProjectDetail> {
    const { data } = await api.delete<ProjectDetail>(`${base}/${id}/resources/${resourceId}`);
    return data;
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

export const remindersService = {
  async getDue(): Promise<Reminder[]> {
    const { data } = await api.get<Reminder[]>("/api/reminders");
    return data;
  },

  async markRead(id: string): Promise<Reminder> {
    const { data } = await api.post<Reminder>(`/api/reminders/${id}/read`);
    return data;
  },
};

/** Server error text (e.g. validation or the secret guard), or a fallback. */
export function apiError(e: unknown, fallback: string): string {
  const data = (e as { response?: { data?: unknown } })?.response?.data;
  if (typeof data === "string" && data) return data;
  const body = data as { message?: string; title?: string } | undefined;
  return body?.message ?? body?.title ?? fallback;
}
