"use client";

import { trServer } from "@/lib/serverText";
import { useEffect, useState } from "react";
import Link from "next/link";
import { CheckCircle2, Loader2, Mail } from "lucide-react";
import { locale, tr, trNodes, useLang } from "@/lib/i18n";
import { findWorkService, type JobMailbox } from "@/services/findWork.service";
import { apiError } from "@/services/projects.service";
import { PasswordInput } from "@/components/ui/PasswordInput";

/**
 * The signed-in user's own mailbox for job-alert emails (Guru, PeoplePerHour, Upwork…). Only this user sees it.
 * The app password is stored encrypted and never shown again.
 */
export function MailboxCard() {
  useLang();
  const [box, setBox] = useState<JobMailbox | null>(null);
  const [address, setAddress] = useState("");
  const [password, setPassword] = useState("");
  const [enabled, setEnabled] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    findWorkService.mailbox().then((b) => {
      setBox(b);
      setAddress(b.address ?? "");
      setEnabled(b.connected ? b.enabled : true);
    }).catch((err) => setError(apiError(err, tr("Could not load the mailbox."))));
  }, []);

  async function run(action: () => Promise<JobMailbox>, after?: () => void) {
    setBusy(true);
    setError("");
    try {
      setBox(await action());
      after?.();
    } catch (err) {
      setError(apiError(err, tr("Could not save the mailbox.")));
    } finally {
      setBusy(false);
    }
  }

  const save = (e: React.FormEvent) => {
    e.preventDefault();
    run(async () => {
      await findWorkService.saveMailbox(address.trim(), password, enabled);
      return findWorkService.checkMailbox();
    }, () => setPassword(""));
  };
  const disconnect = () => {
    if (!confirm(tr("Disconnect this mailbox? The saved app password is deleted."))) return;
    run(async () => {
      await findWorkService.deleteMailbox();
      return findWorkService.mailbox();
    }, () => { setAddress(""); setPassword(""); });
  };

  const input = "w-full px-3.5 py-2.5 rounded-xl border border-gray-200 text-sm focus:outline-none focus:ring-2 focus:ring-indigo-500";
  const label = "block text-sm font-medium text-gray-700 mb-1.5";
  return (
    <form onSubmit={save} className="bg-white rounded-2xl border border-gray-100 shadow-sm p-6">
      <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900 mb-1">
        <Mail className="w-4 h-4 text-indigo-500" /> {tr("My mailbox for job alerts")}
      </h2>
      <p className="text-sm text-gray-500 mb-4">
        {trNodes("Emails from Guru, PeoplePerHour and Upwork in this mailbox become your listings in {link}, scored with your search settings. Only you see this mailbox and its listings. Use a Gmail address with 2-step verification and an app password (Google account → Security → App passwords). The mailbox is only read: nothing is marked, moved or deleted.", {
          link: <Link href="/find-work" className="text-indigo-600 hover:underline">{tr("Find work")}</Link> })}
      </p>

      {!box && !error && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}

      {box && (
        <div className="space-y-4">
          {!box.serverReady && (
            <p className="text-sm text-amber-700 bg-amber-50 rounded-xl px-3 py-2">
              {tr("Not set up on the server yet: an administrator adds the encryption key (MAIL_SECRET_KEY) in the hosting settings.")}
            </p>
          )}
          {box.connected && (
            <div className="text-sm">
              {box.lastError ? (
                <p className="text-red-600">{tr("Last read failed: {lastError}", { lastError: trServer(box.lastError) })}</p>
              ) : (
                <p className="inline-flex items-center gap-1.5 font-medium text-emerald-700">
                  <CheckCircle2 className="w-4 h-4" /> {tr("Connected")}
                  {box.lastResult && <span className="font-normal text-gray-500">— {trServer(box.lastResult)}</span>}
                </p>
              )}
              <p className="text-xs text-gray-400 mt-0.5">
                {box.lastCheckedAt ? tr("Last read {x}", { x: new Date(box.lastCheckedAt).toLocaleString(locale()) }) : tr("Not read yet")}
              </p>
            </div>
          )}
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label className={label}>{tr("Mailbox address")}</label>
              <input type="email" required className={input} value={address} placeholder="name.jobs@gmail.com"
                onChange={(e) => setAddress(e.target.value)} autoComplete="off" />
            </div>
            <div>
              <label className={label}>{tr("App password")} {box.hasPassword && <span className="font-normal text-gray-400">{tr("(saved — leave empty to keep it)")}</span>}</label>
              <PasswordInput className={input} value={password} placeholder={box.hasPassword ? "••••••••••••••••" : tr("16 letters from Google")}
                onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" />
            </div>
          </div>
          <label className="flex items-center gap-2 text-sm text-gray-800">
            <input type="checkbox" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
            {tr("Read this mailbox with every search")}
          </label>
          <div className="flex flex-wrap gap-2">
            <button type="submit" disabled={busy || !box.serverReady}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-60">
              {busy && <Loader2 className="w-4 h-4 animate-spin" />} {box.connected ? tr("Save and read now") : tr("Connect and read now")}
            </button>
            {box.connected && (
              <button type="button" onClick={disconnect} disabled={busy}
                className="px-3 py-2 rounded-xl text-sm text-gray-500 hover:text-red-600 disabled:opacity-50">{tr("Disconnect")}</button>
            )}
          </div>
        </div>
      )}

      {error && <p className="text-xs text-red-600 mt-3">{error}</p>}
    </form>
  );
}
