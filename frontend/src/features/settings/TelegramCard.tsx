"use client";

import { useEffect, useRef, useState } from "react";
import { CheckCircle2, Loader2, Send } from "lucide-react";
import { tr, trNodes, useLang } from "@/lib/i18n";
import { telegramService, type TelegramStatus } from "@/services/telegram.service";
import { apiError } from "@/services/projects.service";

/** Connect the user's Telegram to get the morning digest (overdue, due today, unpaid). */
export function TelegramCard() {
  useLang();
  const [status, setStatus] = useState<TelegramStatus | null>(null);
  const [waiting, setWaiting] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const poll = useRef<ReturnType<typeof setInterval> | null>(null);

  useEffect(() => {
    telegramService.status().then(setStatus).catch((e) => setError(apiError(e, tr("Failed to load Telegram status."))));
    return () => { if (poll.current) clearInterval(poll.current); };
  }, []);

  async function connect() {
    setError("");
    setMessage("");
    // Open the tab right away (inside the click), then point it at the bot once the link is ready
    const tab = window.open("", "_blank");
    try {
      const link = await telegramService.createLink();
      if (tab) tab.location.href = link.url; else window.location.href = link.url;
      setWaiting(true);
      // Wait until the bot reports the chat as linked (up to the code's 15 minutes)
      const until = Date.now() + 15 * 60 * 1000;
      if (poll.current) clearInterval(poll.current);
      poll.current = setInterval(async () => {
        try {
          const s = await telegramService.status();
          if (s.connected || Date.now() > until) {
            clearInterval(poll.current!);
            setWaiting(false);
            setStatus(s);
            if (s.connected) setMessage(tr("Connected. You will get the digest every morning."));
          }
        } catch { /* keep waiting */ }
      }, 3000);
    } catch (e) {
      tab?.close();
      setError(apiError(e, tr("Failed to create the link.")));
    }
  }

  async function act(action: () => Promise<void>, done: string, fallback: string) {
    setBusy(true);
    setError("");
    setMessage("");
    try {
      await action();
      setMessage(done);
      setStatus(await telegramService.status());
    } catch (e) {
      setError(apiError(e, fallback));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-6">
      <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900 mb-1">
        <Send className="rtl:-scale-x-100 w-4 h-4 text-sky-500" /> {tr("Telegram")}
      </h2>
      <p className="text-sm text-gray-500 mb-4">
        {trNodes("A morning message with what is overdue, due today and waiting for payment{x}. Days with nothing to report are skipped. Text and voice messages you send to the bot are saved to {inbox} (voice is turned into text).", { x: status ? ` — ${tr("every day at {digestHour}:00 ({timeZone})", { digestHour: status.digestHour, timeZone: status.timeZone })}` : "", inbox: <b>{tr("Inbox")}</b> })}
      </p>

      {!status && !error && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}

      {status && !status.enabled && (
        <p className="text-sm text-amber-700 bg-amber-50 rounded-xl px-3 py-2">
          {tr("Not set up on the server yet: an administrator adds the bot token (TELEGRAM_BOT_TOKEN) in the hosting settings.")}
        </p>
      )}

      {status?.enabled && (
        <div className="flex flex-wrap items-center gap-2">
          {status.connected ? (
            <>
              <span className="inline-flex items-center gap-1.5 text-sm font-medium text-emerald-700">
                <CheckCircle2 className="w-4 h-4" /> {tr("Connected{x}", { x: status.botUsername ? ` ${tr("to @{botUsername}", { botUsername: status.botUsername })}` : "" })}
              </span>
              <button onClick={() => act(telegramService.sendTest, tr("Sent — check Telegram."), tr("Failed to send."))} disabled={busy}
                className="ms-auto px-3 py-1.5 rounded-lg border border-gray-200 text-xs font-medium text-gray-600 hover:bg-gray-50 disabled:opacity-50">
                {tr("Send now")}
              </button>
              <button onClick={() => confirm(tr("Stop Telegram notifications?")) &&
                act(telegramService.disconnect, tr("Disconnected."), tr("Failed to disconnect."))} disabled={busy}
                className="px-3 py-1.5 rounded-lg text-xs text-gray-500 hover:text-red-600 disabled:opacity-50">
                {tr("Disconnect")}
              </button>
            </>
          ) : waiting ? (
            <span className="inline-flex items-center gap-2 text-sm text-gray-600">
              <Loader2 className="w-4 h-4 animate-spin" /> <span>{trNodes("Press {start} in Telegram — waiting for the bot…", { start: <b>Start</b> })}</span>
            </span>
          ) : (
            <button onClick={connect}
              className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-sky-500 hover:bg-sky-600 text-white text-sm font-medium">
              <Send className="rtl:-scale-x-100 w-4 h-4" /> {tr("Connect Telegram")}
            </button>
          )}
        </div>
      )}

      {message && <p className="text-xs text-emerald-700 mt-3">{message}</p>}
      {error && <p className="text-xs text-red-600 mt-3">{error}</p>}
    </div>
  );
}
