import api, { API_URL } from "@/lib/axios";

/** A personal key an AI assistant (Claude, Meta Muse…) uses to reach the MCP server. */
export interface AccessToken {
  id: string;
  name: string;
  hint: string;         // the key's last characters
  canWrite: boolean;    // may add notes to the Inbox
  createdAt: string;
  lastUsedAt?: string | null;
}

/** The address assistants connect to. */
export const MCP_URL = `${API_URL.replace(/\/$/, "")}/mcp`;

export const tokensService = {
  async list(): Promise<AccessToken[]> {
    const { data } = await api.get<AccessToken[]>("/api/tokens");
    return data;
  },
  /** The key itself comes only in this answer. */
  async create(name: string, canWrite: boolean): Promise<{ info: AccessToken; token: string }> {
    const { data } = await api.post("/api/tokens", { name, canWrite });
    return data;
  },
  async revoke(id: string): Promise<void> {
    await api.delete(`/api/tokens/${id}`);
  },
};
