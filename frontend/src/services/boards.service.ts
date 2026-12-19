import api from "@/lib/axios";

/** How a block looks: a plain step, a weak spot, a solution, an open question or a group's heading. */
export type BlockTone = "plain" | "problem" | "idea" | "question" | "title";

export interface BoardNode {
  id: string;
  position: { x: number; y: number };
  data: { label: string; tone?: BlockTone };
}

export interface BoardEdge {
  id: string;
  source: string;
  target: string;
  sourceHandle?: string | null;
  targetHandle?: string | null;
  label?: string;
}

export interface BoardData {
  nodes: BoardNode[];
  edges: BoardEdge[];
}

export interface BoardSummary {
  id: string;
  title: string;
  prospectId?: string | null;
  prospectName?: string | null;
  topic?: string | null;
  blocks: number;
  updatedAt: string;
}

export interface Board {
  id: string;
  title: string;
  data: BoardData;
  prospectId?: string | null;
  prospectName?: string | null;
  topic?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface ChatTurn {
  role: "user" | "assistant";
  text: string;
}

export interface DiscussAnswer {
  answer: string;
  model: string;
  provider: string;
  fallbackFrom?: string | null;
  fallbackReason?: string | null;
}

/** Diagrams to think about a business. Private to their owner, like notes. */
export const boardsService = {
  async list(params: { prospectId?: string; topic?: string } = {}): Promise<BoardSummary[]> {
    const { data } = await api.get<BoardSummary[]>("/api/boards", { params });
    return data;
  },
  async get(id: string): Promise<Board> {
    const { data } = await api.get<Board>(`/api/boards/${id}`);
    return data;
  },
  async create(body: { title: string; data?: BoardData; prospectId?: string | null; topic?: string | null }): Promise<Board> {
    const { data } = await api.post<Board>("/api/boards", body);
    return data;
  },
  /** Without data only the name and the filing change. */
  async save(id: string, body: { title: string; data?: BoardData; prospectId?: string | null; topic?: string | null }): Promise<Board> {
    const { data } = await api.put<Board>(`/api/boards/${id}`, body);
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/boards/${id}`);
  },
  async discuss(id: string, body: { selection: string; question: string; history: ChatTurn[] }): Promise<DiscussAnswer> {
    const { data } = await api.post<DiscussAnswer>(`/api/boards/${id}/discuss`, body);
    return data;
  },
};

/** The board as text (blocks, then arrows): for the model's context and for "Copy for Claude". */
export function boardOutline(data: BoardData, only?: { nodes: Set<string>; edges: Set<string> }): string {
  const labels = new Map(data.nodes.map((n) => [n.id, n.data.label.replace(/\s+/g, " ").trim() || "(empty)"]));
  const tag = (t?: BlockTone) => (t === "problem" || t === "idea" || t === "question" ? ` [${t}]` : "");
  const nodes = data.nodes.filter((n) => !only || only.nodes.has(n.id));
  const edges = data.edges.filter((e) => !only || only.edges.has(e.id) || (only.nodes.has(e.source) && only.nodes.has(e.target)));
  const lines = nodes.map((n) => `- ${labels.get(n.id)}${tag(n.data.tone)}`);
  const arrows = edges.map((e) => `- ${labels.get(e.source) ?? "?"} → ${labels.get(e.target) ?? "?"}${e.label ? ` (${e.label})` : ""}`);
  // A selection is short: plain lines without the headings
  if (only) return [...lines, ...arrows].join("\n");
  return [lines.length ? `Blocks:\n${lines.join("\n")}` : "", arrows.length ? `Arrows:\n${arrows.join("\n")}` : ""].filter(Boolean).join("\n");
}
