import api from "@/lib/axios";
import type { AccessRights } from "@/services/tokens.service";

/** What an assistant asks for, as it came in the address of /connect. */
export interface ConnectRequest {
  clientId: string | null;
  redirectUri: string | null;
  responseType: string | null;
  codeChallenge: string | null;
  codeChallengeMethod: string | null;
  resource: string | null;
  state: string | null;
}

export interface ConnectInfo {
  app: string;         // "ChatGPT"
  returnHost: string;  // where the answer goes
  denyUrl: string;     // where to go when the user refuses
}

export const connectService = {
  async check(request: ConnectRequest): Promise<ConnectInfo> {
    const { data } = await api.post<ConnectInfo>("/api/oauth/check", request);
    return data;
  },
  /** Allows the access; returns the assistant's address to go back to. */
  async approve(request: ConnectRequest, rights: AccessRights): Promise<string> {
    const { data } = await api.post<{ redirectTo: string }>("/api/oauth/approve", { ...request, rights });
    return data.redirectTo;
  },
};
