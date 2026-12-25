import api from "@/lib/axios";

/** Open = being talked over; Decided = agreed, still to do; Done and Declined are closed. */
export type DiscussionStatus = "Open" | "Decided" | "Done" | "Declined";

/** A topic the user, the connected AI assistants and the developer talk over. Private to its owner. */
export interface Discussion {
  id: string;
  title: string;
  place?: string | null;
  priority: "Low" | "Normal" | "High";
  status: DiscussionStatus;
  /** False = only an assistant says so. */
  confirmed: boolean;
  /** What it came to, or where it stopped. */
  summary?: string | null;
  summaryBy?: string | null;
  summaryAt?: string | null;
  messages: number;
  /** Messages of assistants not seen yet. */
  new: number;
  createdAt: string;
  lastMessageAt: string;
}

export interface DiscussionMessage {
  id: string;
  author: string;
  byUser: boolean;
  text: string;
  /** Set when the message is a conclusion: the status it gave. */
  conclusion?: DiscussionStatus | null;
  createdAt: string;
}

export interface DiscussionThread {
  discussion: Discussion;
  messages: DiscussionMessage[];
}

const post = async (path: string, body?: unknown) => (await api.post<DiscussionThread>(`/api/discussions${path}`, body)).data;

export const discussionsService = {
  async list(): Promise<Discussion[]> {
    const { data } = await api.get<Discussion[]>("/api/discussions");
    return data;
  },
  /** The whole conversation; from now on nothing in it is new. */
  read: (id: string) => post(`/${id}/read`),
  start: (title: string, text: string) => post("", { title, text }),
  reply: (id: string, text: string) => post(`/${id}/messages`, { text }),
  /** An empty conclusion leaves it as it is; the same status then only confirms it. */
  conclude: (id: string, status: DiscussionStatus, summary = "") => post(`/${id}/conclude`, { status, summary }),
  async remove(id: string): Promise<void> {
    await api.delete(`/api/discussions/${id}`);
  },
};
