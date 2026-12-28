"use client";

import { useCallback, useEffect, useState } from "react";
import axios from "axios";
import { KeyRound, Loader2, Lock, Plus, ShieldCheck, UserCheck, UserX, Wand2 } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { usersService } from "@/services/users.service";
import { useAuth } from "@/lib/auth-context";
import { formatDate } from "@/lib/utils";
import type { ManagedUser, UserRole } from "@/types";

const card = "bg-white rounded-2xl border border-gray-100 shadow-sm";
const input =
  "w-full px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";

const ROLES: { value: UserRole; label: string; hint: string }[] = [
  { value: "Admin", label: msg("Admin"), hint: msg("Everything, including users and deleting records") },
  { value: "Manager", label: msg("Manager"), hint: msg("Creates and edits leads, deals, orders and tasks") },
  { value: "Viewer", label: msg("Viewer"), hint: msg("Read-only access") },
];

const ROLE_STYLE: Record<UserRole, string> = {
  Admin: "bg-indigo-50 text-indigo-700",
  Manager: "bg-emerald-50 text-emerald-700",
  Viewer: "bg-gray-100 text-gray-600",
};

/** A random temporary password the administrator hands over outside the CRM. */
function generatePassword() {
  const chars = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789";
  const bytes = crypto.getRandomValues(new Uint8Array(14));
  const body = Array.from(bytes, (b) => chars[b % chars.length]).join("");
  return body + String(bytes[0] % 10); // at least one digit
}

function errorText(e: unknown, fallback: string) {
  if (axios.isAxiosError(e)) {
    const data = e.response?.data as { message?: string } | undefined;
    if (data?.message) return data.message;
    if (e.response?.status === 403) return tr("Only administrators can manage users.");
  }
  return fallback;
}

export function UsersPanel() {
  useLang();
  const { user: me, isAdmin } = useAuth();
  const [users, setUsers] = useState<ManagedUser[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);
  const [resetFor, setResetFor] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setUsers(await usersService.getAll());
    } catch (e) {
      setError(errorText(e, tr("Failed to load users.")));
    }
  }, []);

  useEffect(() => {
    if (isAdmin) load();
  }, [isAdmin, load]);

  /** Runs one change and swaps the returned user into the list. */
  async function apply(id: string, action: () => Promise<ManagedUser>, fallback: string, done?: string) {
    setBusyId(id);
    setError(null);
    setNotice(null);
    try {
      const updated = await action();
      setUsers((list) => (list ?? []).map((u) => (u.id === updated.id ? updated : u)));
      if (done) setNotice(done);
      return true;
    } catch (e) {
      setError(errorText(e, fallback));
      return false;
    } finally {
      setBusyId(null);
    }
  }

  if (!isAdmin) {
    return (
      <div className={`${card} max-w-xl mx-auto p-6 text-sm text-gray-500`}>
        {tr("Only administrators can manage users.")}
      </div>
    );
  }

  const activeCount = users?.filter((u) => u.isActive).length ?? 0;

  return (
    <div className="max-w-4xl mx-auto space-y-4">
      {(error || notice) && (
        <div className={`sticky top-0 z-10 rounded-xl px-4 py-3 text-sm border ${
          error ? "bg-red-50 border-red-100 text-red-700" : "bg-emerald-50 border-emerald-100 text-emerald-700"
        }`}>
          {error ?? notice}
          <button onClick={() => { setError(null); setNotice(null); }} className="float-end text-xs opacity-70 hover:opacity-100">{tr("Close")}</button>
        </div>
      )}

      <section className={card}>
        <div className="flex items-center justify-between gap-3 px-4 sm:px-6 py-4 border-b border-gray-100">
          <div>
            <h2 className="text-sm font-semibold text-gray-900">{tr("Team")}</h2>
            <p className="text-xs text-gray-400 mt-0.5">
              {tr("{x} · role changes apply immediately", { x: users ? tr("{activeCount} active of {n}", { activeCount, n: users.length }) : tr("Loading…") })}
            </p>
          </div>
          {!adding && (
            <button onClick={() => { setAdding(true); setResetFor(null); }}
              className="flex items-center gap-1 px-3 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium shrink-0">
              <Plus className="w-4 h-4" /> {tr("Add user")}
            </button>
          )}
        </div>

        {adding && (
          <AddUserForm
            onCancel={() => setAdding(false)}
            onCreated={(u) => {
              setUsers((list) => [...(list ?? []), u].sort((a, b) => a.fullName.localeCompare(b.fullName)));
              setAdding(false);
              setError(null);
              setNotice(tr("{fullName} can now sign in as {role}. Send them the temporary password privately.", { fullName: u.fullName, role: tr(u.role) }));
            }}
            onError={setError}
          />
        )}

        {!users && !error && (
          <div className="flex justify-center py-10"><Loader2 className="w-5 h-5 animate-spin text-gray-400" /></div>
        )}

        <ul className="divide-y divide-gray-50">
          {users?.map((u) => {
            const isMe = u.id === me?.id;
            const busy = busyId === u.id;
            return (
              <li key={u.id} className={`px-4 sm:px-6 py-4 ${u.isActive ? "" : "bg-gray-50/60"}`}>
                <div className="flex flex-col sm:flex-row sm:items-center gap-3">
                  <div className="flex items-center gap-3 flex-1 min-w-0">
                    <div className={`w-9 h-9 rounded-full flex items-center justify-center text-xs font-semibold shrink-0 ${
                      u.isActive ? "bg-indigo-100 text-indigo-700" : "bg-gray-200 text-gray-500"
                    }`}>
                      {u.fullName.split(" ").map((n) => n[0]).join("").slice(0, 2).toUpperCase()}
                    </div>
                    <div className="min-w-0">
                      <p className={`text-sm font-medium truncate ${u.isActive ? "text-gray-900" : "text-gray-400 line-through"}`}>
                        {u.fullName} {isMe && <span className="text-xs font-normal text-gray-400 no-underline">{tr("(you)")}</span>}
                      </p>
                      <p className="text-xs text-gray-500 truncate">{u.email}</p>
                      <p className="flex flex-wrap items-center gap-1.5 text-[11px] text-gray-400 mt-0.5">
                        {tr("Added {createdAt}", { createdAt: formatDate(u.createdAt) })}
                        {!u.isActive && <span className="px-1.5 rounded bg-gray-200 text-gray-600">{tr("Disabled")}</span>}
                        {u.isLockedOut && <span className="inline-flex items-center gap-0.5 px-1.5 rounded bg-amber-50 text-amber-700"><Lock className="w-3 h-3" /> {tr("Locked after failed sign-ins")}</span>}
                      </p>
                    </div>
                  </div>

                  <div className="flex items-center gap-2 sm:shrink-0">
                    {isMe ? (
                      <span className={`text-xs px-2.5 py-1 rounded-full font-medium ${ROLE_STYLE[u.role]}`}>{tr(u.role)}</span>
                    ) : (
                      <select value={u.role} disabled={busy || !u.isActive} aria-label={tr("Role of {fullName}", { fullName: u.fullName })}
                        onChange={(e) => apply(u.id, () => usersService.update(u.id, { role: e.target.value as UserRole }),
                          tr("Failed to change the role."), tr("{fullName} is now {value}.", { fullName: u.fullName, value: tr(e.target.value) }))}
                        className={`${input} flex-1 min-w-0 sm:w-36 sm:flex-none py-1.5 disabled:opacity-60`}>
                        {ROLES.map((r) => <option key={r.value} value={r.value}>{tr(r.label)}</option>)}
                      </select>
                    )}
                    <button title={tr("Set a new password")} disabled={busy}
                      onClick={() => { setResetFor(resetFor === u.id ? null : u.id); setAdding(false); }}
                      className="p-2 rounded-lg border border-gray-200 text-gray-500 hover:bg-gray-50 disabled:opacity-50">
                      <KeyRound className="w-4 h-4" />
                    </button>
                    {!isMe && (u.isActive ? (
                      <button title={tr("Disable — the user can no longer sign in")} disabled={busy}
                        onClick={() => confirm(tr("Disable {fullName}? They will be signed out and unable to sign in.", { fullName: u.fullName })) &&
                          apply(u.id, () => usersService.update(u.id, { isActive: false }), tr("Failed to disable the user."), tr("{fullName} is disabled.", { fullName: u.fullName }))}
                        className="p-2 rounded-lg border border-gray-200 text-gray-500 hover:text-red-600 hover:border-red-200 disabled:opacity-50">
                        {busy ? <Loader2 className="w-4 h-4 animate-spin" /> : <UserX className="w-4 h-4" />}
                      </button>
                    ) : (
                      <button title={tr("Enable again")} disabled={busy}
                        onClick={() => apply(u.id, () => usersService.update(u.id, { isActive: true }), tr("Failed to enable the user."), tr("{fullName} can sign in again.", { fullName: u.fullName }))}
                        className="p-2 rounded-lg border border-gray-200 text-gray-500 hover:text-emerald-600 hover:border-emerald-200 disabled:opacity-50">
                        {busy ? <Loader2 className="w-4 h-4 animate-spin" /> : <UserCheck className="w-4 h-4" />}
                      </button>
                    ))}
                  </div>
                </div>

                {resetFor === u.id && (
                  <PasswordForm
                    busy={busy}
                    onCancel={() => setResetFor(null)}
                    onSave={async (password) => {
                      const ok = await apply(u.id, () => usersService.resetPassword(u.id, password),
                        tr("Failed to set the password."), tr("New password set for {fullName}. Send it to them privately.", { fullName: u.fullName }));
                      if (ok) setResetFor(null);
                    }}
                  />
                )}
              </li>
            );
          })}
        </ul>
      </section>

      <section className={`${card} p-5`}>
        <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900 mb-3">
          <ShieldCheck className="w-4 h-4 text-indigo-500" /> {tr("Roles")}
        </h2>
        <ul className="space-y-2">
          {ROLES.map((r) => (
            <li key={r.value} className="flex items-start gap-2 text-sm">
              <span className={`text-xs px-2 py-0.5 rounded-full font-medium shrink-0 w-20 text-center ${ROLE_STYLE[r.value]}`}>{tr(r.label)}</span>
              <span className="text-gray-600">{tr(r.hint)}</span>
            </li>
          ))}
        </ul>
        <p className="text-xs text-gray-400 mt-3">
          {tr("You cannot remove your own admin access, and there is always at least one active admin.")}
        </p>
      </section>
    </div>
  );
}

function AddUserForm({ onCancel, onCreated, onError }: {
  onCancel: () => void;
  onCreated: (u: ManagedUser) => void;
  onError: (msg: string) => void;
}) {
  useLang();
  const [draft, setDraft] = useState({ fullName: "", email: "", role: "Manager" as UserRole, password: "" });
  const [saving, setSaving] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    try {
      onCreated(await usersService.create({ ...draft, email: draft.email.trim(), fullName: draft.fullName.trim() }));
    } catch (err) {
      onError(errorText(err, tr("Failed to add the user. Your input is kept.")));
    } finally {
      setSaving(false);
    }
  }

  return (
    <form onSubmit={submit} className="px-4 sm:px-6 py-4 border-b border-gray-100 bg-indigo-50/30 space-y-3">
      <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
        <input className={input} required autoFocus placeholder={tr("Full name")}
          value={draft.fullName} onChange={(e) => setDraft({ ...draft, fullName: e.target.value })} />
        <input className={input} required type="email" placeholder={tr("Email")}
          value={draft.email} onChange={(e) => setDraft({ ...draft, email: e.target.value })} />
        <select className={input} value={draft.role} aria-label={tr("Role")}
          onChange={(e) => setDraft({ ...draft, role: e.target.value as UserRole })}>
          {ROLES.map((r) => <option key={r.value} value={r.value}>{tr(r.label)} — {tr(r.hint)}</option>)}
        </select>
        <PasswordInput value={draft.password} onChange={(password) => setDraft({ ...draft, password })} />
      </div>
      <p className="text-[11px] text-gray-500">
        {tr("Temporary password: at least 8 characters with a digit. Send it to the person privately — it is not shown again.")}
      </p>
      <div className="flex justify-end gap-2">
        <button type="button" onClick={onCancel}
          className="px-3 py-1.5 rounded-lg text-xs text-gray-600 border border-gray-200 bg-white">{tr("Cancel")}</button>
        <button type="submit" disabled={saving}
          className="flex items-center gap-1 px-3 py-1.5 rounded-lg bg-indigo-600 text-white text-xs font-medium disabled:opacity-60">
          {saving && <Loader2 className="w-3 h-3 animate-spin" />} {tr("Add user")}
        </button>
      </div>
    </form>
  );
}

function PasswordForm({ busy, onCancel, onSave }: { busy: boolean; onCancel: () => void; onSave: (p: string) => void }) {
  useLang();
  const [password, setPassword] = useState("");
  return (
    <form onSubmit={(e) => { e.preventDefault(); onSave(password); }}
      className="mt-3 flex flex-col sm:flex-row gap-2 sm:items-center">
      <div className="flex-1"><PasswordInput value={password} onChange={setPassword} /></div>
      <div className="flex justify-end gap-2">
        <button type="button" onClick={onCancel}
          className="px-3 py-1.5 rounded-lg text-xs text-gray-600 border border-gray-200">{tr("Cancel")}</button>
        <button type="submit" disabled={busy || password.length < 8}
          className="flex items-center gap-1 px-3 py-1.5 rounded-lg bg-gray-900 text-surface text-xs font-medium disabled:opacity-50">
          {busy && <Loader2 className="w-3 h-3 animate-spin" />} {tr("Set password")}
        </button>
      </div>
    </form>
  );
}

function PasswordInput({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  useLang();
  return (
    <div className="flex gap-2">
      <input className={input} required minLength={8} type="text" autoComplete="new-password" spellCheck={false}
        placeholder={tr("Temporary password")} value={value} onChange={(e) => onChange(e.target.value)} />
      <button type="button" title={tr("Generate a password")} onClick={() => onChange(generatePassword())}
        className="px-2.5 rounded-xl border border-gray-200 text-gray-500 hover:bg-gray-50 bg-white shrink-0">
        <Wand2 className="w-4 h-4" />
      </button>
    </div>
  );
}
