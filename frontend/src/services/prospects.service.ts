import { msg } from "@/lib/i18n";
import api from "@/lib/axios";

export type ProspectStatus = "Found" | "Researched" | "Contacted" | "Replied" | "Meeting" | "Proposal" | "Won" | "Lost";
export type ProspectLanguage = "he" | "ru" | "en";
export type ProspectFinding = "NoWebsite" | "Unreachable" | "NoBooking" | "NotMobile" | "NoContactForm" | "NoHttps" | "NoWhatsApp" | "Outdated";
/** Unknown = nobody looked for a site yet; NotFound = looked and found none; Listed = the address is filled in. */
export type WebsiteState = "Unknown" | "NotFound" | "Listed";
export type ContactKind = "Message" | "Call" | "Visit" | "Meeting" | "Note";
/** Refused = they asked not to be contacted: the business is marked "do not contact". */
export type ContactOutcome = "None" | "NoAnswer" | "Replied" | "Interested" | "NotNow" | "Refused";
export type MeetingState = "Scheduled" | "Held" | "Cancelled" | "NoShow";

export interface ProspectDraft {
  id: string;
  channel: "whatsapp" | "email" | "facebook" | "instagram" | "other";
  language: ProspectLanguage;
  text: string;
  /** "Muse (AI assistant)". */
  authorName: string;
  updatedAt: string;
}

export interface Prospect {
  id: string;
  name: string;
  groupId?: string | null;
  groupName?: string | null;
  /** Empty means Israel. */
  country?: string | null;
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
  /** The visible problem that makes it a candidate (often written by an assistant). */
  problem?: string | null;
  /** What to offer this business in particular (a note for the user; drafted messages use the group's offer). */
  offer?: string | null;
  /** How many messages AI assistants prepared for this business (one per channel). */
  draftCount?: number;
  /** Of the characteristics this business has, how many are checked. */
  traitsChecked?: number;
  traitsTotal?: number;
  /** The score counted from characteristics with points; absent = none of its characteristics gives points. */
  points?: ProspectPoints | null;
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
  /** The three parts of the score, 0–100 each: need, can they pay, can I reach the owner. */
  scoreNeed?: number | null;
  scoreValue?: number | null;
  scoreReach?: number | null;
  /** Google rating and reviews when the business was found. */
  rating?: number | null;
  reviewCount?: number | null;
  /** They asked not to be contacted: no drafts, no follow-ups. */
  doNotContact: boolean;
  doNotContactReason?: string | null;
  doNotContactAt?: string | null;
  /** The next planned meeting (UTC). */
  nextMeetingAt?: string | null;
  /** The latest answer written in the log. */
  lastOutcome?: ContactOutcome | null;
  /** Google Maps place ID: the only Google data the CRM stores. */
  placeId?: string | null;
}

/** need: 0–100 from the points it has out of all it could have, null = none of them checked yet. */
export interface ProspectPoints {
  need: number | null;
  value: number;
  reach: number;
  earned: number;
  possible: number;
  checked: number;
  total: number;
}

export interface SaveProspect {
  name: string;
  groupId?: string | null;
  /** Empty or "Israel" means Israel. */
  country?: string | null;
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
  problem?: string;
  offer?: string;
  status?: ProspectStatus;
  nextContactAt?: string | null;
  score?: number | null;
  /** With an empty website: true = looked for a site and found none, false = not looked yet. */
  noWebsite?: boolean | null;
  /** Where the site was looked for (defaults to "Found on"). */
  noWebsiteSource?: string | null;
  /** Save even though it looks like a business already in the list. */
  allowDuplicate?: boolean;
  /** Google place ID, when added from a Google search (on create only). */
  placeId?: string | null;
  /** All three set → the score is computed from them. */
  scoreNeed?: number | null;
  scoreValue?: number | null;
  scoreReach?: number | null;
  rating?: number | null;
  reviewCount?: number | null;
}

export interface ProspectContact {
  id: string;
  kind: ContactKind;
  outcome: ContactOutcome;
  occurredAt: string;
  text: string;
  /** Written by the system (meeting planned, moved…). */
  automatic: boolean;
  meetingId?: string | null;
  createdByName: string;
  createdAt: string;
  editedByName?: string | null;
  editedAt?: string | null;
}

export interface Meeting {
  id: string;
  prospectId: string;
  prospectName: string;
  state: MeetingState;
  startsAt: string;
  firstStartsAt: string;
  rescheduleCount: number;
  durationMinutes: number;
  location?: string | null;
  participants?: string | null;
  language: ProspectLanguage;
  goal?: string | null;
  facts?: string | null;
  assumptions?: string | null;
  intro?: string | null;
  questions?: string | null;
  offers?: string | null;
  summary?: string | null;
  agreements?: string | null;
  openQuestions?: string | null;
  impressions?: string | null;
  nextStep?: string | null;
  nextStepAt?: string | null;
  nextStepTaskId?: string | null;
  heldAt?: string | null;
  createdAt: string;
  updatedAt: string;
}

export type MeetingTexts = Pick<Meeting,
  "durationMinutes" | "location" | "participants" | "language" | "goal" | "facts" | "assumptions" | "intro" | "questions" | "offers"
  | "summary" | "agreements" | "openQuestions" | "impressions">;

export interface MeetingPrepDraft { goal: string; facts: string; assumptions: string; intro: string; questions: string; offers: string }

export interface ScorePart { value: number | null; reasons: string[] }
export interface ScoreSuggestion { score: number | null; need: ScorePart; value: ScorePart; reach: ScorePart }

export interface FunnelRow { key: string; label: string; total: number; contacted: number; replied: number; meetings: number; proposals: number; won: number; doNotContact: number }
export interface Funnel { all: FunnelRow; byGroup: FunnelRow[]; byScore: { band: string; contacted: number; replied: number }[] }

/** Local wall-clock time in Israel as typed in a datetime-local field: "2026-12-10T10:00". */
export type IsraelLocal = string;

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
  doNotContact: number;
  /** Planned meetings, including past ones not summed up yet. */
  openMeetings: number;
}

/** A 409 from create/update: the same business (possible = false) or one that only looks like it (possible = true). */
export function duplicateConflict(e: unknown): { message: string; possible: boolean } | null {
  const res = (e as { response?: { status?: number; data?: { message?: string; possible?: boolean } } })?.response;
  if (res?.status !== 409 || !res.data?.message) return null;
  return { message: res.data.message, possible: !!res.data.possible };
}

export const prospectsService = {
  async list(params: {
    status?: ProspectStatus; groupId?: string; noGroup?: boolean; due?: boolean; unscored?: boolean; meetings?: boolean; doNotContact?: boolean; q?: string;
    /** Only businesses that have this characteristic… */
    traitId?: string;
    /** …and for it: "not_checked", "checked" or a value. */
    traitValue?: string;
  }): Promise<Prospect[]> {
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
  async get(id: string): Promise<Prospect> {
    const { data } = await api.get<Prospect>(`/api/prospects/${id}`);
    return data;
  },
  /** The business a client card was made from (404 → null). */
  async byLead(leadId: string): Promise<Prospect | null> {
    try {
      const { data } = await api.get<Prospect>(`/api/prospects/by-lead/${leadId}`);
      return data;
    } catch (e) {
      if ((e as { response?: { status?: number } })?.response?.status === 404) return null;
      throw e;
    }
  },
  /** "I contacted them": a message (or call/visit) written to the log, follow-up planned. */
  async contacted(id: string, body?: { kind?: ContactKind; outcome?: ContactOutcome; text?: string }): Promise<Prospect> {
    const { data } = await api.post<Prospect>(`/api/prospects/${id}/contacted`, body ?? {});
    return data;
  },
  async contacts(id: string): Promise<ProspectContact[]> {
    const { data } = await api.get<ProspectContact[]>(`/api/prospects/${id}/contacts`);
    return data;
  },
  async logContact(id: string, body: { kind: ContactKind; outcome: ContactOutcome; text?: string; occurredAtLocal?: IsraelLocal | null; planFollowUp?: boolean }): Promise<ProspectContact> {
    const { data } = await api.post<ProspectContact>(`/api/prospects/${id}/contacts`, body);
    return data;
  },
  async editContact(id: string, contactId: string, body: { text: string; outcome: ContactOutcome }): Promise<ProspectContact> {
    const { data } = await api.put<ProspectContact>(`/api/prospects/${id}/contacts/${contactId}`, body);
    return data;
  },
  async doNotContact(id: string, reason: string): Promise<void> {
    await api.post(`/api/prospects/${id}/do-not-contact`, { reason });
  },
  async allowContact(id: string, reason: string): Promise<void> {
    await api.post(`/api/prospects/${id}/allow-contact`, { reason });
  },
  async scoreSuggestion(id: string): Promise<ScoreSuggestion> {
    const { data } = await api.get<ScoreSuggestion>(`/api/prospects/${id}/score-suggestion`);
    return data;
  },
  async meetings(id: string): Promise<Meeting[]> {
    const { data } = await api.get<Meeting[]>(`/api/prospects/${id}/meetings`);
    return data;
  },
  /** Planned meetings of every business, soonest first (past ones not summed up included). */
  async openMeetings(): Promise<Meeting[]> {
    const { data } = await api.get<Meeting[]>("/api/prospects/meetings");
    return data;
  },
  async createMeeting(id: string, body: { startsAtLocal: IsraelLocal; durationMinutes?: number; location?: string; participants?: string; language?: ProspectLanguage }): Promise<Meeting> {
    const { data } = await api.post<Meeting>(`/api/prospects/${id}/meetings`, body);
    return data;
  },
  async saveMeeting(id: string, meetingId: string, body: MeetingTexts): Promise<Meeting> {
    const { data } = await api.put<Meeting>(`/api/prospects/${id}/meetings/${meetingId}`, body);
    return data;
  },
  async prep(id: string, meetingId: string, language: ProspectLanguage): Promise<MeetingPrepDraft> {
    const { data } = await api.post<MeetingPrepDraft>(`/api/prospects/${id}/meetings/${meetingId}/prep`, { language });
    return data;
  },
  async moveMeeting(id: string, meetingId: string, startsAtLocal: IsraelLocal, reason?: string): Promise<Meeting> {
    const { data } = await api.post<Meeting>(`/api/prospects/${id}/meetings/${meetingId}/move`, { startsAtLocal, reason });
    return data;
  },
  async meetingHeld(id: string, meetingId: string, body: {
    summary?: string | null; agreements?: string | null; openQuestions?: string | null; impressions?: string | null;
    nextStep?: string | null; nextStepAtLocal?: IsraelLocal | null; noNextStep?: boolean;
  }): Promise<Meeting> {
    const { data } = await api.post<Meeting>(`/api/prospects/${id}/meetings/${meetingId}/held`, body);
    return data;
  },
  async cancelMeeting(id: string, meetingId: string, noShow: boolean, reason?: string): Promise<Meeting> {
    const { data } = await api.post<Meeting>(`/api/prospects/${id}/meetings/${meetingId}/cancel`, { noShow, reason });
    return data;
  },
  async proposal(id: string, meetingId: string, language: ProspectLanguage): Promise<string> {
    const { data } = await api.post<{ text: string }>(`/api/prospects/${id}/meetings/${meetingId}/proposal`, { language });
    return data.text;
  },
  async funnel(): Promise<Funnel> {
    const { data } = await api.get<Funnel>("/api/prospects/funnel");
    return data;
  },
  /** Messages AI assistants prepared for this business, newest first. The CRM never sends them. */
  async drafts(id: string): Promise<ProspectDraft[]> {
    const { data } = await api.get<ProspectDraft[]>(`/api/prospects/${id}/drafts`);
    return data;
  },
  async removeDraft(id: string, draftId: string): Promise<void> {
    await api.delete(`/api/prospects/${id}/drafts/${draftId}`);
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
  /** How much such businesses can usually pay, 0–100 (feeds the score). */
  typicalValue?: number | null;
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

export type TraitKind = "yes_no" | "number" | "text" | "choice";
export type TraitScope = "all" | "group" | "business";

/** A characteristic the user describes businesses with: for all, one group, or one business. */
export interface ProspectTrait {
  id: string;
  name: string;
  kind: TraitKind;
  options: string[];
  scope: TraitScope;
  groupId?: string | null;
  groupName?: string | null;
  prospectId?: string | null;
  prospectName?: string | null;
  sortOrder: number;
  /** How many businesses have it, and how many of them are checked. */
  applies: number;
  checked: number;
  /** The points it gives to the need (0 = none), and for which answers. */
  weight: number;
  pointsFor: string[];
}

export interface SaveProspectTrait {
  name: string;
  kind: TraitKind;
  options?: string[];
  groupId?: string | null;
  prospectId?: string | null;
  sortOrder?: number | null;
  weight?: number;
  pointsFor?: string[];
}

/** One characteristic of one business: value null = not checked yet ("yes"/"no" for yes_no). */
export interface BusinessTrait {
  traitId: string;
  name: string;
  kind: TraitKind;
  options: string[];
  scope: TraitScope;
  groupName?: string | null;
  value: string | null;
  updatedAt?: string | null;
  updatedBy?: string | null;
  /** An AI assistant marked it and no person has confirmed it yet. */
  byAssistant?: boolean;
  /** Where the assistant saw it. */
  source?: string | null;
  weight?: number;
  pointsFor?: string[];
  /** The points this business gets for it; null = not checked, or it gives none. */
  points?: number | null;
}

export const TRAIT_KIND_LABEL: Record<TraitKind, string> = { yes_no: msg("Yes / no"), number: msg("Number"), text: msg("Text"), choice: msg("Choice") };

export const prospectTraitsService = {
  async list(): Promise<ProspectTrait[]> {
    const { data } = await api.get<ProspectTrait[]>("/api/prospect-traits");
    return data;
  },
  async create(body: SaveProspectTrait): Promise<ProspectTrait> {
    const { data } = await api.post<ProspectTrait>("/api/prospect-traits", body);
    return data;
  },
  async update(id: string, body: SaveProspectTrait): Promise<ProspectTrait> {
    const { data } = await api.put<ProspectTrait>(`/api/prospect-traits/${id}`, body);
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/prospect-traits/${id}`);
  },
  async forBusiness(prospectId: string): Promise<BusinessTrait[]> {
    const { data } = await api.get<BusinessTrait[]>(`/api/prospects/${prospectId}/traits`);
    return data;
  },
  /** value null or "" = not checked. Returns the business's characteristics again. */
  async set(prospectId: string, traitId: string, value: string | null): Promise<BusinessTrait[]> {
    const { data } = await api.put<BusinessTrait[]>(`/api/prospects/${prospectId}/traits/${traitId}`, { value });
    return data;
  },
};

/** Israeli phone → WhatsApp number: "050-123-4567" → "972501234567". */
export function whatsappNumber(phone?: string | null): string | null {
  let d = (phone ?? "").replace(/\D/g, "");
  if (d.startsWith("972")) d = d.slice(3);
  d = d.replace(/^0+/, "");
  return d.length >= 8 ? `972${d}` : null;
}

/** An item of the price list. */
export interface ServiceOffer {
  id: string;
  name: string;
  category?: string | null;
  description?: string | null;
  /** The usual price. */
  priceFrom?: number | null;
  priceTo?: number | null;
  currency: string;
  /** While it is set, meetings and proposals use it instead of the usual price. */
  firstPrice?: number | null;
  monthlyFrom?: number | null;
  monthlyTo?: number | null;
  hourlyRate?: number | null;
  hoursFrom?: number | null;
  hoursTo?: number | null;
  days?: number | null;
  /** What the client pays for besides. */
  extras?: string | null;
  terms?: string | null;
  /** False = a draft: it never reaches a client's proposal. */
  approved: boolean;
  /** Site problems it answers. */
  solves: ProspectFinding[];
  isActive: boolean;
  sortOrder: number;
}

export type SaveServiceOffer = Omit<ServiceOffer, "id" | "sortOrder"> & { sortOrder?: number };

export interface PriceChange {
  id: string;
  offerId: string;
  offerName: string;
  author: string;
  /** False = an assistant did it. */
  byUser: boolean;
  /** Added, Deleted, or the changed field. */
  field: string;
  oldValue?: string | null;
  newValue?: string | null;
  createdAt: string;
}

export const serviceOffersService = {
  /** The latest changes of one item or of the whole list, newest first. */
  async history(offerId?: string): Promise<PriceChange[]> {
    const { data } = await api.get<PriceChange[]>("/api/service-offers/history", { params: { offerId } });
    return data;
  },
  async list(): Promise<ServiceOffer[]> {
    const { data } = await api.get<ServiceOffer[]>("/api/service-offers");
    return data;
  },
  async create(body: SaveServiceOffer): Promise<ServiceOffer> {
    const { data } = await api.post<ServiceOffer>("/api/service-offers", body);
    return data;
  },
  async update(id: string, body: SaveServiceOffer): Promise<ServiceOffer> {
    const { data } = await api.put<ServiceOffer>(`/api/service-offers/${id}`, body);
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/service-offers/${id}`);
  },
};

// ── Google search for businesses (only place IDs are stored) ──

export interface PlacesStatus {
  configured: boolean;
  today: number;
  dailyLimit: number;
  month: number;
  monthlyLimit: number;
  /** Google's free requests per month for this kind of search. */
  freePerMonth: number;
  pricePer1000Usd: number;
  /** What this month would cost above the free allowance (0 while the limits hold). */
  estimatedCostUsd: number;
  /** "2027-03-06": when the Google Free Trial ends, for reminders. */
  trialEndsOn: string | null;
  /** This month first, then the five before it. */
  history: { month: string; requests: number }[];
  warnings: string[];
}

export type PlaceState = "New" | "InList" | "MaybeInList" | "DoNotContact";

/** One Google result: shown, never saved (Google's terms). */
export interface PlaceResult {
  placeId: string;
  name: string;
  address: string | null;
  primaryType: string | null;
  mapsUrl: string | null;
  businessStatus: string | null;
  state: PlaceState;
  prospectId: string | null;
  prospectName: string | null;
  reason: string | null;
}

export interface PlaceSearch {
  results: PlaceResult[];
  nextPageToken: string | null;
  usage: PlacesStatus;
}

export const placesService = {
  async status(): Promise<PlacesStatus> {
    const { data } = await api.get<PlacesStatus>("/api/places/status");
    return data;
  },
  async saveSettings(body: { dailyLimit: number; monthlyLimit: number; trialEndsOn: string | null }): Promise<PlacesStatus> {
    const { data } = await api.put<PlacesStatus>("/api/places/settings", body);
    return data;
  },
  async search(body: { type: string; city: string; country?: string; language: string; pageToken?: string | null }): Promise<PlaceSearch> {
    const { data } = await api.post<PlaceSearch>("/api/places/search", body);
    return data;
  },
  async link(prospectId: string, placeId: string): Promise<void> {
    await api.post("/api/places/link", { prospectId, placeId });
  },
  async unlink(prospectId: string): Promise<void> {
    await api.delete(`/api/places/link/${prospectId}`);
  },
};

/** Google Maps link for a stored place ID (Maps URLs: query is required, query_place_id picks the place). */
export function placeUrl(placeId: string, name: string) {
  return `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(name)}&query_place_id=${encodeURIComponent(placeId)}`;
}

export interface CitySuggestion { name: string; nameEn: string }

/**
 * City and street suggestions. Israel: the official register on data.gov.il (Hebrew name, English beside it).
 * Other listed countries: cities with 5,000+ people (GeoNames), the matched spelling beside the name. Streets: Israel only.
 */
export const addressService = {
  async cities(q: string, country?: string): Promise<CitySuggestion[]> {
    const { data } = await api.get<CitySuggestion[]>("/api/address/cities", { params: { q, country: country?.trim() || undefined } });
    return data;
  },
  async streets(city: string, q: string): Promise<string[]> {
    const { data } = await api.get<string[]>("/api/address/streets", { params: { city, q } });
    return data;
  },
};

/** Empty, "Israel" or "ישראל" all mean Israel. */
export function isIsrael(country?: string | null) {
  const c = (country ?? "").trim().toLowerCase();
  return c === "" || c === "israel" || c === "ישראל";
}
