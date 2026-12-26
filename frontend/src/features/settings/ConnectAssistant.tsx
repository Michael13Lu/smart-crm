"use client";

import { useEffect, useMemo, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { AlertCircle, Bot, Loader2 } from "lucide-react";
import { tr, trNodes, useLang } from "@/lib/i18n";
import { useAuth } from "@/lib/auth-context";
import { forgetConnect, rememberConnect } from "@/lib/after-login";
import { connectService, type ConnectInfo, type ConnectRequest } from "@/services/connect.service";
import { apiError } from "@/services/projects.service";
import type { AccessRights } from "@/services/tokens.service";
import { NO_RIGHTS, RightsPicker } from "./RightsPicker";

/** Asks the user whether an assistant may work with their data, and what it may change. Nothing is ticked beforehand. */
export function ConnectAssistant() {
  useLang();
  const params = useSearchParams();
  const router = useRouter();
  const { user, isLoading } = useAuth();
  const [info, setInfo] = useState<ConnectInfo | null>(null);
  const [rights, setRights] = useState<AccessRights>(NO_RIGHTS);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const request = useMemo<ConnectRequest>(() => ({
    clientId: params.get("client_id"),
    redirectUri: params.get("redirect_uri"),
    responseType: params.get("response_type"),
    codeChallenge: params.get("code_challenge"),
    codeChallengeMethod: params.get("code_challenge_method"),
    resource: params.get("resource"),
    state: params.get("state"),
  }), [params]);

  const signedIn = !!user;
  useEffect(() => {
    if (isLoading) return;
    // Come back here after signing in (also when the session turns out to have ended)
    rememberConnect();
    if (!signedIn) {
      router.replace("/login");
      return;
    }
    connectService.check(request).then(setInfo).catch((e) => {
      if (e?.response?.status !== 401) forgetConnect();
      setError(apiError(e, tr("The server is not responding. Reload the page in a minute.")));
    });
  }, [isLoading, signedIn, request, router]);

  async function allow() {
    setBusy(true);
    setError("");
    try {
      const to = await connectService.approve(request, rights);
      forgetConnect();
      window.location.assign(to);
    } catch (e) {
      setError(apiError(e, tr("Failed to connect.")));
      setBusy(false);
    }
  }

  function deny() {
    forgetConnect();
    if (info) window.location.assign(info.denyUrl);
  }

  return (
    <div className="min-h-screen flex items-center justify-center p-6 bg-gray-50">
      <div className="w-full max-w-md bg-white rounded-2xl border border-gray-100 shadow-sm p-6">
        <h1 className="flex items-center gap-2 text-lg font-semibold text-gray-900">
          <Bot className="w-5 h-5 text-violet-500" /> {info ? tr("Connect {app} to Smart CRM?", { app: info.app }) : tr("Connect an assistant")}
        </h1>

        {!info && !error && <Loader2 className="mt-4 w-5 h-5 animate-spin text-gray-400" />}

        {info && user && (
          <>
            <p className="mt-2 text-sm text-gray-500">
              {trNodes("You are signed in as {email}. {app} will be able to read your notes, diagrams, businesses, demos, clients, tasks, orders and income.", { email: <b className="text-gray-700">{user.email}</b>, app: info.app })}
            </p>
            <div className="mt-4 rounded-xl border border-gray-200 p-3">
              <p className="mb-2 text-xs font-medium text-gray-700">{tr("Besides reading, it may:")}</p>
              <RightsPicker value={rights} onChange={setRights} disabled={busy} />
            </div>
            <p className="mt-3 text-xs text-gray-500">
              {tr("Allow this only if you have just started connecting {app} yourself. The access ends in 90 days; change or revoke it any time in Settings → AI assistants. You will go back to {returnHost}.", { app: info.app, returnHost: info.returnHost })}
            </p>
            <div className="mt-5 flex gap-2">
              <button type="button" onClick={allow} disabled={busy}
                className="flex-1 flex items-center justify-center gap-1.5 px-3 py-2.5 rounded-xl bg-violet-600 hover:bg-violet-700 text-white text-sm font-medium disabled:opacity-50">
                {busy && <Loader2 className="w-4 h-4 animate-spin" />} {tr("Allow")}
              </button>
              <button type="button" onClick={deny} disabled={busy}
                className="flex-1 px-3 py-2.5 rounded-xl border border-gray-200 text-sm font-medium text-gray-700 hover:bg-gray-50 disabled:opacity-50">
                {tr("Cancel")}
              </button>
            </div>
          </>
        )}

        {error && (
          <p role="alert" className="mt-4 flex items-start gap-2 text-sm text-red-700">
            <AlertCircle className="w-4 h-4 mt-0.5 shrink-0" /> {error}
          </p>
        )}
      </div>
    </div>
  );
}
