"use client";

import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import { timerService } from "@/services/timer.service";
import { useAuth } from "@/lib/auth-context";
import type { TimerStopResult, WorkTimer } from "@/types";

interface TimerContextValue {
  timer: WorkTimer | null;
  /** The last stop that wrote time into a journal — open order pages reload when it is theirs. */
  lastLogged: (TimerStopResult & { at: number }) | null;
  start: (projectId: string) => Promise<void>;
  stop: (summary?: string) => Promise<TimerStopResult>;
  cancel: () => Promise<void>;
}

const TimerContext = createContext<TimerContextValue | null>(null);

export function TimerProvider({ children }: { children: ReactNode }) {
  const { isManager } = useAuth();
  const [timer, setTimer] = useState<WorkTimer | null>(null);
  const [lastLogged, setLastLogged] = useState<TimerContextValue["lastLogged"]>(null);

  // The timer lives on the server, so it survives reloads and shows on every device.
  useEffect(() => {
    if (!isManager) return;
    timerService.current().then(setTimer).catch(() => { /* no timer shown */ });
  }, [isManager]);

  const start = useCallback(async (projectId: string) => {
    const previous = timer;
    const started = await timerService.start(projectId);
    setTimer(started);
    // Switching orders logs the previous one on the server: let its page reload.
    if (previous && previous.projectId !== projectId)
      setLastLogged({ projectId: previous.projectId, hours: 0, logged: true, at: Date.now() });
  }, [timer]);

  const stop = useCallback(async (summary?: string) => {
    const result = await timerService.stop(summary);
    setTimer(null);
    setLastLogged({ ...result, at: Date.now() });
    return result;
  }, []);

  const cancel = useCallback(async () => {
    await timerService.cancel();
    setTimer(null);
  }, []);

  return (
    <TimerContext.Provider value={{ timer, lastLogged, start, stop, cancel }}>
      {children}
    </TimerContext.Provider>
  );
}

export function useTimer() {
  const ctx = useContext(TimerContext);
  if (!ctx) throw new Error("useTimer must be used within TimerProvider");
  return ctx;
}

/** h:mm:ss since the given moment, ticking every second. */
export function useElapsed(startedAt: string | undefined) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    if (!startedAt) return;
    const t = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(t);
  }, [startedAt]);
  if (!startedAt) return "";
  const secs = Math.max(0, Math.floor((now - new Date(startedAt).getTime()) / 1000));
  const h = Math.floor(secs / 3600);
  const m = Math.floor((secs % 3600) / 60);
  const s = secs % 60;
  return `${h}:${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}`;
}
