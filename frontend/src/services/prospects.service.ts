import api from "@/lib/axios";

export type ProspectStatus = "Found" | "Researched" | "Contacted" | "Replied" | "Meeting" | "Proposal" | "Won" | "Lost";
export type ProspectLanguage = "he" | "ru" | "en";
export type ProspectFinding = "NoWebsite" | "Unreachable" | "NoBooking" | "NotMobile" | "NoContactForm" | "NoHttps" | "NoWhatsApp" | "Outdated";
/** Unknown = nobody looked for a site yet; NotFound = looked and found none; Listed = the address is filled in. */
export type WebsiteState = "Unknown" | "NotFound" | "Listed";

export interface Prospect {
  id: string;
  name: string;
  groupId?: string | null;
  groupName?: string | null;
  city?: string | null;
  address?: string | null;
  phone?: string | null;
  website?: string | null;
  websiteState: WebsiteState;
  /** When and where the site was looked for (NotFound only). */
  websiteSearchedAt?: string | null;
  websiteSearchNote?: string | null;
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
  /** With an empty website: true = looked for a site and found none, false = not looked yet. */
  noWebsite?: boolean | null;
  /** Where the site was looked for (defaults to "Found on"). */
  noWebsiteSource?: string | null;
  /** Save even though it looks like a business already in the list. */
  allowDuplicate?: boolean;
}

export interface ImportProspectsResult {
  created: number;
  audited: number;
  /** index = position of the row in the request. */
  skipped: { name: string; reason: string; index: number }[];
}

export type ImportVerdict = "New" | "Duplicate" | "PossibleDuplicate" | "Invalid";

/** What importing a row would do, before anything is saved. */
export interface ImportCheck {
  index: number;
  verdict: ImportVerdict;
  reason?: string | null;
  existingId?: string | null;
}

/** Rows per import request (the server's limit); a longer file is sent in parts. */
export const IMPORT_CHUNK = 100;

export interface ProspectStats {
  byStatus: Record<ProspectStatus, number>;
  /** Business count per group id; "none" = without a group. */
  byGroup: Record<string, number>;
  followUpsDue: number;
  total: number;
  /** Businesses without a score yet. */
  unscored: number;
}

/** A 409 from create/update: the same business (possible = false) or one that only looks like it (possible = true). */
export function duplicateConflict(e: unknown): { message: string; possible: boolean } | null {
  const res = (e as { response?: { status?: number; data?: { message?: string; possible?: boolean } } })?.response;
  if (res?.status !== 409 || !res.data?.message) return null;
  return { message: res.data.message, possible: !!res.data.possible };
}

export const prospectsService = {
  async list(params: { status?: ProspectStatus; groupId?: string; noGroup?: boolean; due?: boolean; unscored?: boolean; q?: string }): Promise<Prospect[]> {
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
  /** What importing these rows would do (new / duplicate / possible duplicate / invalid). Saves nothing. */
  async checkImport(items: SaveProspect[]): Promise<ImportCheck[]> {
    const { data } = await api.post<ImportCheck[]>("/api/prospects/import/check", { items }, { timeout: 120_000 });
    return data;
  },
  /** Up to IMPORT_CHUNK businesses at once (a research list); duplicates are skipped by the server. */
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
