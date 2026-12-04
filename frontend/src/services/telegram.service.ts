import api from "@/lib/axios";

export interface TelegramStatus {
  enabled: boolean;      // the server has a bot token
  connected: boolean;    // this user's chat is linked
  botUsername?: string | null;
  digestHour: number;
  timeZone: string;
}

export const telegramService = {
  async status(): Promise<TelegramStatus> {
    const { data } = await api.get<TelegramStatus>("/api/telegram");
    return data;
  },
  async createLink(): Promise<{ url: string; code: string; expiresAt: string }> {
    const { data } = await api.post("/api/telegram/link");
    return data;
  },
  async sendTest(): Promise<void> {
    await api.post("/api/telegram/test");
  },
  async disconnect(): Promise<void> {
    await api.delete("/api/telegram");
  },
};
