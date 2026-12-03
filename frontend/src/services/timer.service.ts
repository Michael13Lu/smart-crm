import api from "@/lib/axios";
import type { TimerStopResult, WorkTimer } from "@/types";

/** The signed-in user's work timer (one at a time). Stopping writes the time into the order journal. */
export const timerService = {
  async current(): Promise<WorkTimer | null> {
    const res = await api.get<WorkTimer>("/api/projects/timer");
    return res.status === 204 ? null : res.data;
  },

  async start(projectId: string): Promise<WorkTimer> {
    const { data } = await api.post<WorkTimer>(`/api/projects/${projectId}/timer/start`);
    return data;
  },

  async stop(summary?: string): Promise<TimerStopResult> {
    const { data } = await api.post<TimerStopResult>("/api/projects/timer/stop", { summary: summary || undefined });
    return data;
  },

  async cancel(): Promise<void> {
    await api.delete("/api/projects/timer");
  },
};
