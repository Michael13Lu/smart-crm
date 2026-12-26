import { msg } from "@/lib/i18n";
import api from "@/lib/axios";
import type { ChatTurn } from "@/services/boards.service";
import type { ProspectTrait, TraitKind } from "@/services/prospects.service";

export type TraitIdeaStatus = "proposed" | "discussing" | "accepted" | "rejected";
export type TraitIdeaStance = "for" | "against" | "note";

export interface TraitIdeaComment {
  id: string;
  stance: TraitIdeaStance;
  text: string;
  authorName: string;
  byAssistant: boolean;
  createdAt: string;
}

/** A candidate characteristic on a group's brainstorm board. Only a person accepts it; then it is a characteristic. */
export interface TraitIdea {
  id: string;
  groupId?: string | null;
  name: string;
  kind: TraitKind;
  options: string[];
  why?: string | null;
  howToCheck?: string | null;
  weight: number;
  pointsFor: string[];
  status: TraitIdeaStatus;
  reason?: string | null;
  proposedBy: string;
  byAssistant: boolean;
  decidedBy?: string | null;
  decidedAt?: string | null;
  traitId?: string | null;
  /** Accepted, but its characteristic was deleted since. */
  traitDeleted: boolean;
  x: number;
  y: number;
  createdAt: string;
  updatedAt: string;
  comments: TraitIdeaComment[];
}

export interface Brainstorm {
  groupId?: string | null;
  title: string;
  businesses: number;
  /** What these businesses are already described by. */
  characteristics: ProspectTrait[];
  ideas: TraitIdea[];
}

export interface BrainstormSummary {
  groupId?: string | null;
  title: string;
  businesses: number;
  open: number;
  accepted: number;
  rejected: number;
}

export interface SaveTraitIdea {
  name: string;
  kind: TraitKind;
  options?: string[];
  why?: string | null;
  howToCheck?: string | null;
  weight?: number;
  pointsFor?: string[];
  groupId?: string | null;
  x?: number;
  y?: number;
  /** The model that suggested it, when its suggestion is put on the board. */
  fromModel?: string | null;
}

/** A card the model suggested; problem set = it cannot go on the board (already there, already a characteristic…). */
export interface TraitIdeaSuggestion {
  name: string;
  kind: string;
  options: string[];
  why?: string | null;
  howToCheck?: string | null;
  problem?: string | null;
  weight?: number;
  pointsFor?: string[];
}

export interface BrainstormAnswer {
  answer: string;
  model: string;
  provider: string;
  fallbackFrom?: string | null;
  fallbackReason?: string | null;
  suggestions: TraitIdeaSuggestion[];
}

export const TRAIT_IDEA_STATUS_LABEL: Record<TraitIdeaStatus, string> = {
  proposed: msg("Proposed"), discussing: msg("Discussing"), accepted: msg("Accepted"), rejected: msg("Rejected"),
};

/** "all" in the address = the board of all businesses. */
export const boardKey = (groupId?: string | null) => groupId ?? "all";

export const traitIdeasService = {
  async boards(): Promise<BrainstormSummary[]> {
    const { data } = await api.get<BrainstormSummary[]>("/api/trait-ideas/boards");
    return data;
  },
  async board(groupId: string | null): Promise<Brainstorm> {
    const { data } = await api.get<Brainstorm>("/api/trait-ideas/board", { params: groupId ? { groupId } : {} });
    return data;
  },
  async create(body: SaveTraitIdea): Promise<TraitIdea> {
    const { data } = await api.post<TraitIdea>("/api/trait-ideas", body);
    return data;
  },
  async update(id: string, body: SaveTraitIdea): Promise<TraitIdea> {
    const { data } = await api.put<TraitIdea>(`/api/trait-ideas/${id}`, body);
    return data;
  },
  async move(id: string, x: number, y: number): Promise<void> {
    await api.put(`/api/trait-ideas/${id}/position`, { x, y });
  },
  async accept(id: string): Promise<TraitIdea> {
    const { data } = await api.post<TraitIdea>(`/api/trait-ideas/${id}/accept`, {});
    return data;
  },
  async reject(id: string, reason: string): Promise<TraitIdea> {
    const { data } = await api.post<TraitIdea>(`/api/trait-ideas/${id}/reject`, { reason });
    return data;
  },
  async reopen(id: string): Promise<TraitIdea> {
    const { data } = await api.post<TraitIdea>(`/api/trait-ideas/${id}/reopen`, {});
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/trait-ideas/${id}`);
  },
  async comment(id: string, stance: TraitIdeaStance, text: string): Promise<TraitIdea> {
    const { data } = await api.post<TraitIdea>(`/api/trait-ideas/${id}/comments`, { stance, text });
    return data;
  },
  async removeComment(id: string, commentId: string): Promise<TraitIdea> {
    const { data } = await api.delete<TraitIdea>(`/api/trait-ideas/${id}/comments/${commentId}`);
    return data;
  },
  async discuss(body: { groupId: string | null; ideaId?: string | null; question: string; history: ChatTurn[] }): Promise<BrainstormAnswer> {
    const { data } = await api.post<BrainstormAnswer>("/api/trait-ideas/discuss", body);
    return data;
  },
};
