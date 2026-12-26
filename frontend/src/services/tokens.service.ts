import api, { API_URL } from "@/lib/axios";

/** What a key may do besides reading. Every key reads; a new key writes nothing until allowed. */
export interface AccessRights {
  notes: boolean;       // add notes
  businesses: boolean;  // add and update businesses, write down contacts
  tasks: boolean;       // add tasks, mark them done
  orders: boolean;      // turn businesses into clients, add and update own orders, write down payments
  requests: boolean;    // start discussions, reply in them, write conclusions
  jobs: boolean;        // add and update vacancies and search profiles of Find job
}

/** A personal key an AI assistant (Claude, Meta Muse…) uses to reach the MCP server. */
export interface AccessToken {
  id: string;
  name: string;
  hint: string;         // the key's last characters
  rights: AccessRights;
  createdAt: string;
  lastUsedAt?: string | null;
  expiresAt?: string | null; // for an assistant that signed in through the site (ChatGPT)
}

/** One change an assistant made through MCP. */
export interface AssistantAction {
  id: string;
  keyName: string;
  tool: string;
  objectType: string;   // business, contact, note
  objectId?: string | null;
  objectName: string;
  summary: string;
  createdAt: string;
}

/** The address assistants connect to. */
export const MCP_URL = `${API_URL.replace(/\/$/, "")}/mcp`;

export const tokensService = {
  async list(): Promise<AccessToken[]> {
    const { data } = await api.get<AccessToken[]>("/api/tokens");
    return data;
  },
  /** The key itself comes only in this answer. */
  async create(name: string, rights: AccessRights): Promise<{ info: AccessToken; token: string }> {
    const { data } = await api.post("/api/tokens", { name, rights });
    return data;
  },
  async setRights(id: string, rights: AccessRights): Promise<AccessToken> {
    const { data } = await api.put<AccessToken>(`/api/tokens/${id}/rights`, rights);
    return data;
  },
  async revoke(id: string): Promise<void> {
    await api.delete(`/api/tokens/${id}`);
  },
  async actions(limit = 30): Promise<AssistantAction[]> {
    const { data } = await api.get<AssistantAction[]>("/api/tokens/actions", { params: { limit } });
    return data;
  },
};
