"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { discussionsService, type NewReplies } from "@/services/discussions.service";

const POLL_MS = 60_000;

interface Replies { topics: NewReplies[]; count: number; failed: boolean; refresh: () => void }
const RepliesContext = createContext<Replies>({ topics: [], count: 0, failed: false, refresh: () => {} });

/** What the assistants wrote in the discussions and the user has not read: for the bell and the menu, asked for once a minute. */
export function RepliesProvider({ children }: { children: ReactNode }) {
  const [topics, setTopics] = useState<NewReplies[]>([]);
  const [failed, setFailed] = useState(false);

  const refresh = useCallback(() => {
    discussionsService.unread().then((t) => { setTopics(t); setFailed(false); }).catch(() => setFailed(true));
  }, []);

  useEffect(() => {
    const first = setTimeout(refresh, 0);
    const timer = setInterval(refresh, POLL_MS);
    window.addEventListener("focus", refresh);
    return () => { clearTimeout(first); clearInterval(timer); window.removeEventListener("focus", refresh); };
  }, [refresh]);

  const value = useMemo(() => ({ topics, count: topics.reduce((n, t) => n + t.count, 0), failed, refresh }), [topics, failed, refresh]);
  return <RepliesContext.Provider value={value}>{children}</RepliesContext.Provider>;
}

export const useReplies = () => useContext(RepliesContext);
