"use client";

import { useEffect, useState } from "react";

/**
 * Asks the server for suggestions a moment after the user stops typing.
 * `load` returns null when there is nothing to ask (too short, not in Israel); errors simply mean no suggestions.
 * While the next answer is on its way the previous suggestions stay, so the dropdown does not blink at every key press.
 */
export function useSuggestions<T>(key: string, load: () => Promise<T[]> | null, delayMs = 250): T[] {
  const [found, setFound] = useState<{ key: string; items: T[] }>({ key: "", items: [] });

  useEffect(() => {
    let cancelled = false;
    const timer = setTimeout(() => {
      const request = load();
      if (!request) {
        if (!cancelled) setFound({ key, items: [] });
        return;
      }
      request
        .then((items) => { if (!cancelled) setFound({ key, items }); })
        .catch(() => { if (!cancelled) setFound({ key, items: [] }); });
    }, delayMs);
    return () => { cancelled = true; clearTimeout(timer); };
    // `key` stands for everything `load` depends on.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, delayMs]);

  return found.items;
}
