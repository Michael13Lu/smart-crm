"use client";

import { useEffect, useState } from "react";
import { Bot, Check, Copy, History, KeyRound, Loader2, Trash2 } from "lucide-react";
import { tokensService, MCP_URL, type AccessRights, type AccessToken, type AssistantAction } from "@/services/tokens.service";
import { apiError } from "@/services/projects.service";

/** A value with a button that copies it. */
function CopyField({ value, label }: { value: string; label: string }) {
  const [copied, setCopied] = useState(false);
  return (
    <div>
      <p className="text-xs font-medium text-gray-500 mb-1">{label}</p>
      <div className="flex items-start gap-2">
        <code className="flex-1 min-w-0 break-all text-xs bg-gray-50 border border-gray-200 rounded-lg px-2.5 py-2 text-gray-800">{value}</code>
        <button type="button" aria-label={`Copy ${label}`}
          onClick={async () => { await navigator.clipboard.writeText(value); setCopied(true); setTimeout(() => setCopied(false), 1500); }}
          className="shrink-0 p-2 rounded-lg border border-gray-200 text-gray-500 hover:bg-gray-50">
          {copied ? <Check className="w-3.5 h-3.5 text-emerald-600" /> : <Copy className="w-3.5 h-3.5" />}
        </button>
      </div>
    </div>
  );
}

const when = (iso?: string | null) => (iso ? new Date(iso).toLocaleString() : "never");

/** The kinds of writing a key can be allowed, in the order shown. */
const RIGHTS: { key: keyof AccessRights; label: string }[] = [
  { key: "notes", label: "Add notes" },
  { key: "businesses", label: "Add & update businesses" },
  { key: "tasks", label: "Tasks" },
  { key: "orders", label: "Clients & orders" },
];
const NO_RIGHTS: AccessRights = { notes: false, businesses: false, tasks: false, orders: false };

function describe(r: AccessRights) {
  const allowed = RIGHTS.filter((x) => r[x.key]).map((x) => x.label.toLowerCase());
  return allowed.length ? `Reads; may ${allowed.join(", ")}` : "Reads only";
}

/** Checkboxes for the rights, used in the form and on each key. */
function RightsPicker({ value, onChange, disabled }: { value: AccessRights; onChange: (r: AccessRights) => void; disabled?: boolean }) {
  return (
    <span className="flex flex-wrap items-center gap-x-3 gap-y-1">
      {RIGHTS.map((x) => (
        <label key={x.key} className="flex items-center gap-1.5 text-xs text-gray-600">
          <input type="checkbox" checked={value[x.key]} disabled={disabled}
            onChange={(e) => onChange({ ...value, [x.key]: e.target.checked })} />
          {x.label}
        </label>
      ))}
    </span>
  );
}

/**
 * Keys for AI assistants (Claude, Meta Muse or any MCP client) that read the user's notes, diagrams and businesses
 * through the MCP server and, when allowed, add notes and fill the outreach funnel. A key is shown once.
 * Below the keys: what the assistants changed lately.
 */
export function AssistantsCard() {
  const [tokens, setTokens] = useState<AccessToken[] | null>(null);
  const [actions, setActions] = useState<AssistantAction[] | null>(null);
  const [name, setName] = useState("");
  const [rights, setRights] = useState<AccessRights>(NO_RIGHTS);
  const [busy, setBusy] = useState(false);
  const [saving, setSaving] = useState<string | null>(null);
  const [fresh, setFresh] = useState<{ name: string; token: string } | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    tokensService.list().then(setTokens).catch((e) => setError(apiError(e, "Failed to load the keys.")));
    tokensService.actions().then(setActions).catch(() => setActions([]));
  }, []);

  async function changeRights(t: AccessToken, next: AccessRights) {
    setSaving(t.id);
    setError("");
    try {
      const saved = await tokensService.setRights(t.id, next);
      setTokens((list) => (list ?? []).map((x) => (x.id === t.id ? saved : x)));
    } catch (err) {
      setError(apiError(err, "Failed to change what the key may do."));
    } finally {
      setSaving(null);
    }
  }

  async function create(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      const made = await tokensService.create(name.trim(), rights);
      setFresh({ name: made.info.name, token: made.token });
      setTokens((list) => [made.info, ...(list ?? [])]);
      setName("");
      setRights(NO_RIGHTS);
    } catch (err) {
      setError(apiError(err, "Failed to make the key."));
    } finally {
      setBusy(false);
    }
  }

  async function revoke(t: AccessToken) {
    if (!confirm(`Revoke the key “${t.name}”? The assistant that uses it will lose access at once.`)) return;
    setError("");
    try {
      await tokensService.revoke(t.id);
      setTokens((list) => (list ?? []).filter((x) => x.id !== t.id));
    } catch (err) {
      setError(apiError(err, "Failed to revoke the key."));
    }
  }

  return (
    <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-6">
      <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900 mb-1">
        <Bot className="w-4 h-4 text-violet-500" /> AI assistants (MCP)
      </h2>
      <p className="text-sm text-gray-500 mb-4">
        Let Claude, Meta Muse or another assistant that supports MCP read your notes, diagrams, businesses, tasks and orders. Every key reads;
        tick what else it may do — add notes to your <b>Inbox</b>, add businesses and keep their stage and contacts, keep tasks, add orders and write down payments. Nothing is
        ever sent to a business from here. Make a key for each place you use it. A key is shown once, so copy it right away;
        revoke it here when you no longer need it.
      </p>

      <CopyField label="Server address" value={MCP_URL} />

      <form onSubmit={create} className="mt-4 flex flex-wrap items-center gap-2">
        <input value={name} onChange={(e) => setName(e.target.value)} maxLength={60} placeholder="Where you will use it, e.g. Claude Code"
          className="flex-1 min-w-48 px-3 py-2 rounded-xl border border-gray-200 text-sm focus:outline-none focus:ring-2 focus:ring-violet-200" />
        <button type="submit" disabled={busy || !name.trim()}
          className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-violet-600 hover:bg-violet-700 text-white text-sm font-medium disabled:opacity-50">
          {busy ? <Loader2 className="w-4 h-4 animate-spin" /> : <KeyRound className="w-4 h-4" />} Make a key
        </button>
        <div className="basis-full flex flex-wrap items-center gap-2">
          <span className="text-xs text-gray-500">Besides reading, it may:</span>
          <RightsPicker value={rights} onChange={setRights} />
        </div>
      </form>

      {fresh && (
        <div className="mt-4 space-y-3 rounded-xl border border-amber-200 bg-amber-50/60 p-3">
          <p className="text-xs text-amber-800">
            The key for <b>{fresh.name}</b>. Copy it now: it will not be shown again. Keep it like a password, and never put it in a
            shared file or a public repository.
          </p>
          <CopyField label="Key" value={fresh.token} />
          <CopyField label="Claude Code: run in a terminal"
            value={`claude mcp add --transport http smart-crm ${MCP_URL} --header "Authorization: Bearer ${fresh.token}"`} />
          <p className="text-xs text-gray-500">
            Other assistants: add a custom MCP connector with the server address and the header{" "}
            <code className="text-gray-700">Authorization: Bearer &lt;key&gt;</code>.
          </p>
          <button type="button" onClick={() => setFresh(null)} className="text-xs text-gray-500 hover:text-gray-800">I copied it — hide</button>
        </div>
      )}

      <div className="mt-4">
        {!tokens && !error && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}
        {tokens?.length === 0 && <p className="text-xs text-gray-400">No keys yet.</p>}
        {tokens && tokens.length > 0 && (
          <ul className="divide-y divide-gray-100">
            {tokens.map((t) => (
              <li key={t.id} className="flex items-center gap-3 py-2">
                <div className="flex-1 min-w-0">
                  <p className="text-sm text-gray-800 truncate">
                    {t.name} <span className="text-xs text-gray-400">…{t.hint}</span>
                  </p>
                  <p className="text-xs text-gray-400">
                    {describe(t.rights)} · last used {when(t.lastUsedAt)}
                  </p>
                  <div className="mt-1 flex items-center gap-2">
                    <RightsPicker value={t.rights} disabled={saving === t.id} onChange={(next) => changeRights(t, next)} />
                    {saving === t.id && <Loader2 className="w-3 h-3 animate-spin text-gray-400" />}
                  </div>
                </div>
                <button type="button" onClick={() => revoke(t)} aria-label={`Revoke ${t.name}`}
                  className="p-1.5 rounded-lg text-gray-400 hover:text-red-600 hover:bg-red-50">
                  <Trash2 className="w-4 h-4" />
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>

      {actions && actions.length > 0 && (
        <div className="mt-5">
          <h3 className="flex items-center gap-1.5 text-xs font-semibold text-gray-700 mb-1">
            <History className="w-3.5 h-3.5 text-gray-400" /> What assistants changed lately
          </h3>
          <ul className="divide-y divide-gray-50 max-h-64 overflow-y-auto">
            {actions.map((a) => (
              <li key={a.id} className="py-1.5 text-xs text-gray-600">
                <span className="text-gray-400">{when(a.createdAt)}</span> · <b className="font-medium text-gray-700">{a.keyName}</b>{" "}
                {a.objectType} <span className="text-gray-800">“{a.objectName}”</span> — {a.summary}
              </li>
            ))}
          </ul>
        </div>
      )}

      {error && <p className="text-xs text-red-600 mt-3">{error}</p>}
    </div>
  );
}
