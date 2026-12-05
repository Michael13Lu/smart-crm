import api from "@/lib/axios";

export type ProspectStatus = "Found" | "Researched" | "Contacted" | "Replied" | "Meeting" | "Proposal" | "Won" | "Lost";
export type ProspectLanguage = "he" | "ru" | "en";
export type ProspectFinding = "NoWebsite" | "Unreachable" | "NoBooking" | "NotMobile" | "NoContactForm" | "NoHttps" | "NoWhatsApp" | "Outdated";

export interface Prospect {
  id: string;
  name: string;
  groupId?: string | null;
  groupName?: string | null;
  city?: string | null;
  address?: string | null;
  phone?: string | null;
  website?: string | null;
  email?: string | null;
  socialUrl?: string | null;
  contactPerson?: string | null;
  language: ProspectLanguage;
  source?: string | null;
  status: ProspectStatus;
  notes?: string | null;
  /** How promising, 0–100, from the user's own research. */
  score?: number | null;
  auditedAt?: string | null;
  siteReachable?: boolean | null;
  https?: boolean | null;
  mobileFriendly?: boolean | null;
  hasBooking?: boolean | null;
  hasContactForm?: boolean | null;
  hasWhatsApp?: boolean | null;
  copyrightYear?: number | null;
  auditError?: string | null;
  findings: ProspectFinding[];
  contactCount: number;
  lastContactAt?: string | null;
  nextContactAt?: string | null;
  leadId?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface SaveProspect {
  name: string;
  groupId?: string | null;
  city?: string;
  address?: string;
  phone?: string;
  website?: string;
  email?: string;
  socialUrl?: string;
  contactPerson?: string;
  language?: ProspectLanguage;
  source?: string;
  notes?: string;
  status?: ProspectStatus;
  nextContactAt?: string | null;
  score?: number | null;
}

export interface ImportProspectsResult {
  created: number;
  audited: number;
  skipped: { name: string; reason: string }[];
}

export interface ProspectStats {
  byStatus: Record<ProspectStatus, number>;
  /** Business count per group id; "none" = without a group. */
  byGroup: Record<string, number>;
  followUpsDue: number;
  total: number;
}

export const prospectsService = {
  async list(params: { status?: ProspectStatus; groupId?: string; noGroup?: boolean; due?: boolean; q?: string }): Promise<Prospect[]> {
    const { data } = await api.get<Prospect[]>("/api/prospects", { params });
    return data;
  },
  async stats(): Promise<ProspectStats> {
    const { data } = await api.get<ProspectStats>("/api/prospects/stats");
    return data;
  },
  async create(body: SaveProspect): Promise<Prospect> {
    const { data } = await api.post<Prospect>("/api/prospects", body);
    return data;
  },
  /** Many businesses at once (a research list); duplicates are skipped by the server. */
  async importMany(items: SaveProspect[]): Promise<ImportProspectsResult> {
    const { data } = await api.post<ImportProspectsResult>("/api/prospects/import", { items }, { timeout: 300_000 });
    return data;
  },
  async update(id: string, body: SaveProspect): Promise<Prospect> {
    const { data } = await api.put<Prospect>(`/api/prospects/${id}`, body);
    return data;
  },
  async audit(id: string): Promise<Prospect> {
    const { data } = await api.post<Prospect>(`/api/prospects/${id}/audit`);
    return data;
  },
  async message(id: string, language: ProspectLanguage, kind: "first" | "followup"): Promise<string> {
    const { data } = await api.post<{ text: string }>(`/api/prospects/${id}/message`, { language, kind });
    return data.text;
  },
  async contacted(id: string): Promise<Prospect> {
    const { data } = await api.post<Prospect>(`/api/prospects/${id}/contacted`);
    return data;
  },
  async makeClient(id: string): Promise<Prospect> {
    const { data } = await api.post<Prospect>(`/api/prospects/${id}/client`);
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/prospects/${id}`);
  },
};

export interface ProspectGroup {
  id: string;
  name: string;
  isActive: boolean;
  needsBooking: boolean;
  offerHe?: string | null;
  offerRu?: string | null;
  offerEn?: string | null;
  sortOrder: number;
  prospectCount: number;
}

export type SaveProspectGroup = Omit<ProspectGroup, "id" | "prospectCount" | "sortOrder"> & { sortOrder?: number };

export const prospectGroupsService = {
  async list(): Promise<ProspectGroup[]> {
    const { data } = await api.get<ProspectGroup[]>("/api/prospect-groups");
    return data;
  },
  async create(body: SaveProspectGroup): Promise<ProspectGroup> {
    const { data } = await api.post<ProspectGroup>("/api/prospect-groups", body);
    return data;
  },
  async update(id: string, body: SaveProspectGroup): Promise<ProspectGroup> {
    const { data } = await api.put<ProspectGroup>(`/api/prospect-groups/${id}`, body);
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/prospect-groups/${id}`);
  },
};

/** Israeli phone → WhatsApp number: "050-123-4567" → "972501234567". */
export function whatsappNumber(phone?: string | null): string | null {
  let d = (phone ?? "").replace(/\D/g, "");
  if (d.startsWith("972")) d = d.slice(3);
  d = d.replace(/^0+/, "");
  return d.length >= 8 ? `972${d}` : null;
}
