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

/** One topic with messages of assistants the user has not read; author, text and messageId are of the first of them. */
export interface NewReplies {
  id: string;
  title: string;
  count: number;
  messageId: string;
  author: string;
  /** Its beginning. */
  text: string;
  at: string;
}

export interface DiscussionThread {
  discussion: Discussion;
  messages: DiscussionMessage[];
}

/** The free models that can be asked with a button, and how many answers are left for 24 hours. */
export interface Advisers {
  advisers: { provider: string; name: string }[];
  left: number;
}

export interface Opinions {
  thread: DiscussionThread;
  /** The models that did not answer. */
  failed: { name: string; reason: string }[];
}

const post = async (path: string, body?: unknown) => (await api.post<DiscussionThread>(`/api/discussions${path}`, body)).data;

export const discussionsService = {
  async list(): Promise<Discussion[]> {
    const { data } = await api.get<Discussion[]>("/api/discussions");
    return data;
  },
  /** Topics with something new, the latest first. Marks nothing as read. */
  async unread(): Promise<NewReplies[]> {
    const { data } = await api.get<NewReplies[]>("/api/discussions/unread");
    return data;
  },
  /** The whole conversation; from now on nothing in it is new. */
  read: (id: string) => post(`/${id}/read`),
  start: (title: string, text: string) => post("", { title, text }),
  reply: (id: string, text: string) => post(`/${id}/messages`, { text }),
  async advisers(): Promise<Advisers> {
    return (await api.get<Advisers>("/api/discussions/advisers")).data;
  },
  /** Each model reads the topic and answers in it once. Marks nothing as read. */
  async ask(id: string, providers: string[]): Promise<Opinions> {
    return (await api.post<Opinions>(`/api/discussions/${id}/opinions`, { providers }, { timeout: 200_000 })).data;
  },
  /** An empty conclusion leaves it as it is; the same status then only confirms it. */
  conclude: (id: string, status: DiscussionStatus, summary = "") => post(`/${id}/conclude`, { status, summary }),
  async remove(id: string): Promise<void> {
    await api.delete(`/api/discussions/${id}`);
  },
};
