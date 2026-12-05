"use client";

import { useState } from "react";
import { CheckCircle2, FileUp, Loader2, X } from "lucide-react";
import {
  prospectsService, type ImportProspectsResult, type ProspectGroup, type ProspectLanguage, type SaveProspect,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { scoreStyle } from "./constants";

/** One CSV line turned into a business, plus what the user decides in the preview. */
interface Row {
  key: number;
  item: SaveProspect;
  groupText: string;
  selected: boolean;
}

const MAX_ROWS = 100;

/** RFC-4180-ish CSV: quotes, doubled quotes, commas/newlines inside quotes. Delimiter , ; or tab, guessed from the header. */
export function parseCsv(text: string): string[][] {
  const src = text.replace(/^﻿/, "");
  const head = src.slice(0, src.indexOf("\n") >= 0 ? src.indexOf("\n") : src.length);
  const delim = [",", ";", "\t"].sort((a, b) => head.split(b).length - head.split(a).length)[0];
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = "";
  let quoted = false;
  for (let i = 0; i < src.length; i++) {
    const c = src[i];
    if (quoted) {
      if (c === '"' && src[i + 1] === '"') { cell += '"'; i++; }
      else if (c === '"') quoted = false;
      else cell += c;
    } else if (c === '"' && cell === "") quoted = true;
    else if (c === delim) { row.push(cell); cell = ""; }
    else if (c === "\n" || c === "\r") {
      if (c === "\r" && src[i + 1] === "\n") i++;
      row.push(cell); cell = "";
      if (row.some((x) => x.trim())) rows.push(row);
      row = [];
    } else cell += c;
  }
  row.push(cell);
  if (row.some((x) => x.trim())) rows.push(row);
  return rows;
}

// Column names we understand (lower case, English or Russian).
const COLUMNS: Record<string, string[]> = {
  name: ["name", "business", "название", "бизнес"],
  group: ["group", "группа", "category", "категория"],
  phone: ["phone", "телефон"],
  website: ["website", "site", "сайт"],
  address: ["address", "адрес"],
  city: ["city", "город"],
  score: ["score", "баллы", "points"],
  language: ["language", "lang", "язык"],
  email: ["email", "e-mail"],
  contact: ["contact person", "contact", "контакт"],
  source: ["sources", "source", "источник", "источники"],
  notes: ["notes", "заметки"],
};
// Columns that go into the notes, with a short label.
const NOTE_COLUMNS: [string[], string][] = [
  [["google rating", "rating", "рейтинг"], "Rating"],
  [["reviews", "отзывы"], "Reviews"],
  [["pain zones", "pains", "weaknesses", "боли", "слабые стороны"], "Pain zones"],
  [["strengths", "сильные стороны"], "Strengths"],
  [["offer", "предложение"], "Offer"],
  [["first step", "первый шаг"], "First step"],
];

// Pages that are not the business's own site: social → social link, booking/directory → a note.
const SOCIAL = /(^|\.)(instagram\.com|facebook\.com|fb\.com|tiktok\.com)$/i;
const NOT_OWN_SITE = /(^|\.)(calmark\.(io|co\.il)|smartor\.co\.il|easy\.co\.il|d\.co\.il|b144\.co\.il|linktr\.ee|wa\.me)$/i;

const GROUP_HINTS: [string, RegExp][] = [
  ["clinic", /clinic|dent|doctor|medic|клиник|стомат|врач|רופא|שיניים|מרפאה/i],
  ["beauty", /beauty|barber|hair|salon|nail|fitness|spa|красот|салон|парикмах|фитнес|מספרה|יופי/i],
  ["auto", /garage|auto|car|workshop|гараж|авто|мастерск|מוסך/i],
  ["professional", /account|lawyer|law|cpa|бухгалт|юрист|адвокат|רואה חשבון|עורך דין/i],
];

function hint(text: string) {
  return GROUP_HINTS.find(([, re]) => re.test(text))?.[0];
}

/** The group for a CSV value: same name first, then the same kind of business. */
function matchGroup(text: string, groups: ProspectGroup[]): string | null {
  const active = groups.filter((g) => g.isActive);
  const t = text.trim().toLowerCase();
  if (!t) return null;
  const exact = active.find((g) => g.name.toLowerCase() === t);
  if (exact) return exact.id;
  const h = hint(t);
  return (h && active.find((g) => hint(g.name) === h)?.id) || null;
}

function hostOf(value: string): string | null {
  const v = value.trim().replace(/\s*\(.*\)\s*$/, "").trim();
  if (!v || !/[a-z0-9-]+\.[a-z]{2,}/i.test(v)) return null;
  try {
    return new URL(/^https?:\/\//i.test(v) ? v : `https://${v}`).host.replace(/^www\./, "");
  } catch {
    return null;
  }
}

function toRows(table: string[][], groups: ProspectGroup[], minScore: number): { rows: Row[]; error?: string } {
  if (table.length < 2) return { rows: [], error: "The file has no rows under the header." };
  const header = table[0].map((h) => h.trim().toLowerCase());
  const col = (names: string[]) => header.findIndex((h) => names.includes(h));
  const idx = Object.fromEntries(Object.entries(COLUMNS).map(([k, names]) => [k, col(names)]));
  if (idx.name < 0) return { rows: [], error: "No “Name” column in the file." };
  const noteIdx = NOTE_COLUMNS.map(([names, label]) => [col(names), label] as const).filter(([i]) => i >= 0);

  const rows = table.slice(1).map((cells, i): Row | null => {
    const get = (k: string) => (idx[k] >= 0 ? (cells[idx[k]] ?? "").trim() : "");
    const name = get("name");
    if (!name) return null;
    const notes: string[] = [];
    const site = get("website");
    const host = hostOf(site);
    let website: string | undefined;
    let socialUrl: string | undefined;
    if (host && SOCIAL.test(host)) socialUrl = /^https?:/i.test(site) ? site.replace(/\s*\(.*\)$/, "") : `https://${host}`;
    else if (host && NOT_OWN_SITE.test(host)) notes.push(`Online page (not own site): ${host}`);
    else if (host) website = site.replace(/\s*\(.*\)\s*$/, "").trim();
    const phone = /\d{7,}/.test(get("phone").replace(/\D/g, "")) ? get("phone").replace(/\s*\(.*\)$/, "") : undefined;
    for (const [ci, label] of noteIdx) {
      const v = (cells[ci] ?? "").trim();
      if (v && v !== "—") notes.push(`${label}: ${v}`);
    }
    if (get("notes")) notes.push(get("notes"));
    const scoreNum = Number(get("score"));
    const score = get("score") !== "" && Number.isFinite(scoreNum) ? Math.max(0, Math.min(100, Math.round(scoreNum))) : null;
    const lang = get("language").toLowerCase();
    const groupText = get("group");
    const address = get("address");
    return {
      key: i,
      groupText,
      selected: score === null || score >= minScore,
      item: {
        name,
        groupId: matchGroup(groupText, groups),
        phone,
        website,
        socialUrl,
        address: address && address !== "—" ? address : undefined,
        city: get("city") || undefined,
        email: get("email") || undefined,
        contactPerson: get("contact") || undefined,
        language: (["he", "ru", "en"].includes(lang) ? lang : "he") as ProspectLanguage,
        source: get("source").split(/[;,]/)[0].trim() || "Research list",
        notes: notes.join("\n") || undefined,
        score,
      },
    };
  }).filter((r): r is Row => r !== null);
  if (rows.length > MAX_ROWS) return { rows: [], error: `At most ${MAX_ROWS} businesses at a time; the file has ${rows.length}.` };
  return { rows };
}

interface Props {
  groups: ProspectGroup[];
  onClose: () => void;
  onImported: () => void;
}

/**
 * Import a research list (CSV): preview every row, pick which ones to add and fix their group,
 * then the server adds them, skips duplicates and checks the sites.
 */
export function ImportDialog({ groups, onClose, onImported }: Props) {
  const [rows, setRows] = useState<Row[] | null>(null);
  const [fileName, setFileName] = useState("");
  const [minScore, setMinScore] = useState(55);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ImportProspectsResult | null>(null);

  async function load(file: File) {
    setError("");
    setResult(null);
    setFileName(file.name);
    const parsed = toRows(parseCsv(await file.text()), groups, minScore);
    setRows(parsed.error ? null : parsed.rows);
    if (parsed.error) setError(parsed.error);
  }

  function selectByScore(min: number) {
    setMinScore(min);
    setRows((list) => list?.map((r) => ({ ...r, selected: r.item.score == null || r.item.score >= min })) ?? null);
  }

  const update = (key: number, change: (r: Row) => Row) => setRows((list) => list?.map((r) => (r.key === key ? change(r) : r)) ?? null);
  const chosen = rows?.filter((r) => r.selected) ?? [];

  async function doImport() {
    setBusy(true);
    setError("");
    try {
      setResult(await prospectsService.importMany(chosen.map((r) => r.item)));
      onImported();
    } catch (e) {
      setError(apiError(e, "Import failed."));
    } finally {
      setBusy(false);
    }
  }

  const activeGroups = groups.filter((g) => g.isActive);

  return (
    <div className="bg-white border border-indigo-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-sm font-semibold text-gray-900">Import a research list (CSV)</h3>
        <button onClick={onClose} className="p-1 rounded hover:bg-gray-100" aria-label="Close"><X className="w-4 h-4" /></button>
      </div>

      {result ? (
        <div className="space-y-2 text-sm">
          <p className="inline-flex items-center gap-1.5 text-emerald-700">
            <CheckCircle2 className="w-4 h-4" /> Added {result.created} {result.created === 1 ? "business" : "businesses"}
            {result.audited > 0 && `, ${result.audited} sites checked`}.
          </p>
          {result.skipped.length > 0 && (
            <div>
              <p className="text-gray-700">Skipped {result.skipped.length}:</p>
              <ul className="list-disc pl-5 text-gray-600">
                {result.skipped.map((s, i) => <li key={i}>{s.name} — {s.reason}</li>)}
              </ul>
            </div>
          )}
          <button onClick={onClose} className="px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700">Done</button>
        </div>
      ) : (
        <>
          <p className="text-xs text-gray-500">
            Columns: Name (required), Group, Phone, Website, Address, City, Score, Language, Source, Notes. Rating, Reviews,
            Pain zones, Strengths, Offer and First step go into the notes. Instagram/Facebook become the social link; booking pages
            (calmark, smartor) are noted, not checked as the business&apos;s site.
          </p>
          <label className="inline-flex items-center gap-2 px-3 py-2 text-sm rounded-lg border border-dashed border-gray-300 cursor-pointer hover:bg-gray-50">
            <FileUp className="w-4 h-4" /> {fileName || "Choose a CSV file"}
            <input type="file" accept=".csv,text/csv,.txt" className="hidden"
              onChange={(e) => { const f = e.target.files?.[0]; if (f) load(f); e.target.value = ""; }} />
          </label>

          {rows && (
            <>
              <div className="flex flex-wrap items-center gap-3 text-sm">
                <label className="inline-flex items-center gap-1.5 text-gray-700">
                  Select score ≥
                  <input type="number" min={0} max={100} value={minScore} onChange={(e) => selectByScore(Number(e.target.value) || 0)}
                    className="w-16 px-2 py-1 text-sm border border-gray-200 rounded-lg" />
                </label>
                <button onClick={() => setRows(rows.map((r) => ({ ...r, selected: true })))} className="text-indigo-600 hover:underline">All</button>
                <button onClick={() => setRows(rows.map((r) => ({ ...r, selected: false })))} className="text-indigo-600 hover:underline">None</button>
                <span className="text-gray-500">{chosen.length} of {rows.length} selected</span>
              </div>

              <div className="overflow-x-auto border border-gray-100 rounded-lg">
                <table className="w-full text-sm">
                  <thead className="bg-gray-50 text-xs text-gray-500">
                    <tr>
                      <th className="p-2 w-8"></th>
                      <th className="p-2 text-left">Score</th>
                      <th className="p-2 text-left">Business</th>
                      <th className="p-2 text-left">Group</th>
                      <th className="p-2 text-left">Phone</th>
                      <th className="p-2 text-left">Site / page</th>
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((r) => (
                      <tr key={r.key} className={`border-t border-gray-100 ${r.selected ? "" : "opacity-50"}`}>
                        <td className="p-2">
                          <input type="checkbox" checked={r.selected} onChange={(e) => update(r.key, (x) => ({ ...x, selected: e.target.checked }))} />
                        </td>
                        <td className="p-2">
                          {r.item.score != null && (
                            <span className={`px-1.5 py-0.5 rounded text-xs font-semibold ${scoreStyle(r.item.score)}`}>{r.item.score}</span>
                          )}
                        </td>
                        <td className="p-2 text-gray-900" dir="auto">{r.item.name}{r.item.language === "ru" && <span className="ml-1 text-xs text-gray-400">RU</span>}</td>
                        <td className="p-2">
                          <select value={r.item.groupId ?? ""} title={r.groupText ? `In the file: ${r.groupText}` : undefined}
                            onChange={(e) => update(r.key, (x) => ({ ...x, item: { ...x.item, groupId: e.target.value || null } }))}
                            className={`px-2 py-1 text-xs border rounded-lg bg-white ${r.item.groupId ? "border-gray-200" : "border-amber-300"}`}>
                            {activeGroups.map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
                            <option value="">No group</option>
                          </select>
                        </td>
                        <td className="p-2 text-gray-600 whitespace-nowrap">{r.item.phone ?? "—"}</td>
                        <td className="p-2 text-gray-600">{r.item.website ?? (r.item.socialUrl ? "social page" : "—")}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <button onClick={doImport} disabled={busy || chosen.length === 0}
                className="inline-flex items-center gap-1.5 px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
                {busy && <Loader2 className="w-4 h-4 animate-spin" />}
                {busy ? "Adding and checking sites…" : `Import ${chosen.length}`}
              </button>
            </>
          )}
        </>
      )}
      {error && <p className="text-sm text-red-700">{error}</p>}
    </div>
  );
}
