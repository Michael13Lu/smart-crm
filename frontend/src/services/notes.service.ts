import api from "@/lib/axios";

/** Assistant = added by an AI assistant through the MCP server. */
export type NoteSource = "Web" | "Telegram" | "TelegramVoice" | "Assistant";
/** None = not a voice note; Pending = being turned into text; Failed = gave up (can be tried again). */
export type NoteVoiceState = "None" | "Pending" | "Done" | "Failed";
/** inbox = still to sort; active = everything not archived; archived; all. */
export type NotesView = "inbox" | "active" | "archived" | "all";

export interface Note {
  id: string;
  text: string;
  source: NoteSource;
  voiceSeconds?: number | null;
  voiceState: NoteVoiceState;
  voiceError?: string | null;
  prospectId?: string | null;
  prospectName?: string | null;
  topic?: string | null;
  isArchived: boolean;
  inInbox: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface NotesSummary {
  inbox: number;
  topics: { topic: string; count: number }[];
}

/** Quick notes: typed here or sent to the Telegram bot. Private to their owner. */
export const notesService = {
  async list(params: { view?: NotesView; prospectId?: string; topic?: string; q?: string } = {}): Promise<Note[]> {
    const { data } = await api.get<Note[]>("/api/notes", { params });
    return data;
  },
  async summary(): Promise<NotesSummary> {
    const { data } = await api.get<NotesSummary>("/api/notes/summary");
    return data;
  },
  async create(body: { text: string; prospectId?: string | null; topic?: string | null }): Promise<Note> {
    const { data } = await api.post<Note>("/api/notes", body);
    return data;
  },
  /** Text and filing together. Empty business and topic = back in the Inbox. */
  async update(id: string, body: { text: string; prospectId?: string | null; topic?: string | null }): Promise<Note> {
    const { data } = await api.put<Note>(`/api/notes/${id}`, body);
    return data;
  },
  async archive(id: string): Promise<Note> {
    const { data } = await api.post<Note>(`/api/notes/${id}/archive`);
    return data;
  },
  async unarchive(id: string): Promise<Note> {
    const { data } = await api.post<Note>(`/api/notes/${id}/unarchive`);
    return data;
  },
  async transcribe(id: string): Promise<Note> {
    const { data } = await api.post<Note>(`/api/notes/${id}/transcribe`);
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/notes/${id}`);
  },
};
