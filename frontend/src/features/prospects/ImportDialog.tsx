"use client";

import { useState } from "react";
import { CheckCircle2, Download, FileUp, Loader2, X } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import {
  IMPORT_CHUNK, prospectsService, type ImportCheck, type ProspectGroup, type ProspectLanguage, type SaveProspect,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { scoreStyle } from "./constants";

/** One CSV line turned into a business, plus what the server says about it and what the user decides in the preview. */
interface Row {
  key: number;
  /** Line in the file where the row starts (the header is line 1). */
  line: number;
  item: SaveProspect;
  groupText: string;
  selected: boolean;
  check?: ImportCheck;
}

/** A row that was not added, for the report. */
interface Problem {
  line: number;
  name: string;
  reason: string;
}

interface Outcome {
  created: number;
  audited: number;
  problems: Problem[];
}

/** The server checks at most this many rows at once; a longer list should be split into several files. */
const MAX_ROWS = 1000;

/** RFC-4180-ish CSV with the line each row starts on. Quotes, doubled quotes, commas/newlines inside quotes; delimiter , ; or tab, guessed from the header. */
export function parseCsvLines(text: string): { cells: string[]; line: number }[] {
  const src = text.replace(/^﻿/, "");
  const head = src.slice(0, src.indexOf("\n") >= 0 ? src.indexOf("\n") : src.length);
  const delim = [",", ";", "\t"].sort((a, b) => head.split(b).length - head.split(a).length)[0];
  const rows: { cells: string[]; line: number }[] = [];
  let row: string[] = [];
  let cell = "";
  let quoted = false;
  let line = 1;
  let rowLine = 1;
  const end = () => {
    row.push(cell);
    cell = "";
    if (row.some((x) => x.trim())) rows.push({ cells: row, line: rowLine });
    row = [];
  };
  for (let i = 0; i < src.length; i++) {
    const c = src[i];
    if (quoted) {
      if (c === '"' && src[i + 1] === '"') { cell += '"'; i++; }
      else if (c === '"') quoted = false;
      else {
        if (c === "\n") line++;
        cell += c;
      }
    } else if (c === '"' && cell === "") quoted = true;
    else if (c === delim) { row.push(cell); cell = ""; }
    else if (c === "\n" || c === "\r") {
      if (c === "\r" && src[i + 1] === "\n") i++;
      end();
      line++;
      rowLine = line;
    } else cell += c;
  }
  end();
  return rows;
}

export function parseCsv(text: string): string[][] {
  return parseCsvLines(text).map((r) => r.cells);
}

/** The file as text. Excel often saves Hebrew as Windows-1255: say how to fix it instead of showing garbage. */
async function readText(file: File): Promise<string> {
  const bytes = await file.arrayBuffer();
  try {
    return new TextDecoder("utf-8", { fatal: true }).decode(bytes);
  } catch {
    throw new Error(`${tr("This file is not saved as UTF-8, so Hebrew and Russian would come out garbled.")} `
      + tr("In Excel: File → Save As → “CSV UTF-8 (Comma delimited)”, then choose the new file."));
  }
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
  rating: ["google rating", "rating", "рейтинг"],
  reviews: ["reviews", "отзывы", "review count"],
};
// Columns that go into the notes, with a short label.
const NOTE_COLUMNS: [string[], string][] = [
  [["pain zones", "pains", "weaknesses", "боли", "слабые стороны"], "Pain zones"],
  [["strengths", "сильные стороны"], "Strengths"],
  [["offer", "предложение"], "Offer"],
  [["first step", "первый шаг"], "First step"],
];

// Pages that are not the business's own site: social → social link, booking/directory → a note.
const SOCIAL = /(^|\.)(instagram\.com|facebook\.com|fb\.com|tiktok\.com)$/i;
const NOT_OWN_SITE = /(^|\.)(calmark\.(io|co\.il)|smartor\.co\.il|easy\.co\.il|d\.co\.il|b144\.co\.il|linktr\.ee|wa\.me)$/i;
// A Website cell that says the researcher looked and found no site. An empty cell means nobody looked.
const NO_SITE = /^(—|–|-|none|no|n\/a|нет|אין)$/i;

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

function toRows(table: { cells: string[]; line: number }[], groups: ProspectGroup[]): { rows: Row[]; error?: string } {
  if (table.length < 2) return { rows: [], error: tr("The file has no rows under the header.") };
  const header = table[0].cells.map((h) => h.trim().toLowerCase());
  const col = (names: string[]) => header.findIndex((h) => names.includes(h));
  const idx = Object.fromEntries(Object.entries(COLUMNS).map(([k, names]) => [k, col(names)]));
  if (idx.name < 0) return { rows: [], error: tr("No “Name” column in the file.") };
  const noteIdx = NOTE_COLUMNS.map(([names, label]) => [col(names), label] as const).filter(([i]) => i >= 0);

  const rows = table.slice(1).map(({ cells, line }, i): Row => {
    const get = (k: string) => (idx[k] >= 0 ? (cells[idx[k]] ?? "").trim() : "");
    const notes: string[] = [];
    const site = get("website");
    const siteBase = site.replace(/\s*\(.*\)\s*$/, "").trim();
    const host = hostOf(site);
    let website: string | undefined;
    let socialUrl: string | undefined;
    let noWebsite: boolean | undefined;
    if (host && SOCIAL.test(host)) {
      socialUrl = /^https?:/i.test(site) ? siteBase : `https://${host}`;
      noWebsite = true;
    } else if (host && NOT_OWN_SITE.test(host)) {
      notes.push(`Online page (not own site): ${host}`);
      noWebsite = true;
    } else if (host) website = siteBase;
    else if (NO_SITE.test(siteBase)) noWebsite = true;
    // Phones stay text exactly as written: leading zeros are kept, and never guessed back if the file lost them.
    const phone = /\d{7,}/.test(get("phone").replace(/\D/g, "")) ? get("phone").replace(/\s*\(.*\)$/, "") : undefined;
    for (const [ci, label] of noteIdx) {
      const v = (cells[ci] ?? "").trim();
      if (v && v !== "—") notes.push(`${label}: ${v}`);
    }
    if (get("notes")) notes.push(get("notes"));
    const scoreNum = Number(get("score"));
    const score = get("score") !== "" && Number.isFinite(scoreNum) ? Math.max(0, Math.min(100, Math.round(scoreNum))) : null;
    // Rating and number of reviews are kept as numbers: they feed the "can they pay" part of the score.
    const ratingNum = Number(get("rating").replace(",", "."));
    const rating = get("rating") && Number.isFinite(ratingNum) && ratingNum >= 0 && ratingNum <= 5 ? ratingNum : null;
    const reviewsNum = Number(get("reviews").replace(/[\s,]/g, ""));
    const reviewCount = get("reviews") && Number.isInteger(reviewsNum) && reviewsNum >= 0 ? reviewsNum : null;
    const lang = get("language").toLowerCase();
    const groupText = get("group");
    const address = get("address");
    const source = get("source").split(/[;,]/)[0].trim() || "Research list";
    return {
      key: i,
      line,
      groupText,
      selected: false,
      item: {
        name: get("name"),
        groupId: matchGroup(groupText, groups),
        phone,
        website,
        socialUrl,
        noWebsite,
        noWebsiteSource: noWebsite ? source : undefined,
        address: address && address !== "—" ? address : undefined,
        city: get("city") || undefined,
        email: get("email") || undefined,
        contactPerson: get("contact") || undefined,
        language: (["he", "ru", "en"].includes(lang) ? lang : "he") as ProspectLanguage,
        source,
        notes: notes.join("\n") || undefined,
        score,
        rating,
        reviewCount,
      },
    };
  });
  if (rows.length > MAX_ROWS) return { rows: [], error: tr("At most {max_rows} businesses per file; this one has {n}. Split it into several files.", { max_rows: MAX_ROWS, n: rows.length }) };
  return { rows };
}

/** New rows are picked by score; duplicates and invalid rows never; possible duplicates only by hand. */
function autoSelect(r: Row, minScore: number) {
  const fresh = !r.check || r.check.verdict === "New";
  return fresh && (r.item.score == null || r.item.score >= minScore);
}

/** Only new rows and possible duplicates can be ticked. */
const selectable = (r: Row) => !r.check || r.check.verdict === "New" || r.check.verdict === "PossibleDuplicate";

function downloadReport(problems: Problem[], fileName: string) {
  const q = (v: string | number) => `"${String(v).replace(/"/g, '""')}"`;
  const csv = ["Line,Name,Reason", ...problems.map((p) => [p.line, p.name, p.reason].map(q).join(","))].join("\r\n");
  const url = URL.createObjectURL(new Blob(["﻿" + csv], { type: "text/csv;charset=utf-8" }));
  const a = document.createElement("a");
  a.href = url;
  a.download = tr("{x}-not-imported.csv", { x: fileName.replace(/\.[^.]+$/, "") || "import" });
  a.click();
  URL.revokeObjectURL(url);
}

interface Props {
  groups: ProspectGroup[];
  onClose: () => void;
  onImported: () => void;
}

/**
 * Import a research list (CSV): the server first says which rows are new, already in the list, possible duplicates
 * (a branch, a shared phone) or invalid; the user picks rows and fixes groups; then the rows are sent in parts,
 * the sites checked, and every row that was not added is listed with its line in the file.
 */
export function ImportDialog({ groups, onClose, onImported }: Props) {
  useLang();
  const [rows, setRows] = useState<Row[] | null>(null);
  const [fileName, setFileName] = useState("");
  const [minScore, setMinScore] = useState(55);
  const [error, setError] = useState("");
  const [checking, setChecking] = useState(false);
  const [progress, setProgress] = useState<{ done: number; total: number } | null>(null);
  const [result, setResult] = useState<Outcome | null>(null);

  async function load(file: File) {
    setError("");
    setResult(null);
    setRows(null);
    setFileName(file.name);
    let parsed: { rows: Row[]; error?: string };
    try {
      parsed = toRows(parseCsvLines(await readText(file)), groups);
    } catch (e) {
      setError(e instanceof Error ? e.message : tr("Could not read the file."));
      return;
    }
    if (parsed.error) { setError(parsed.error); return; }

    setChecking(true);
    try {
      const checks = await prospectsService.checkImport(parsed.rows.map((r) => r.item));
      const withChecks = parsed.rows.map((r, i) => ({ ...r, check: checks[i] }));
      setRows(withChecks.map((r) => ({ ...r, selected: autoSelect(r, minScore) })));
    } catch (e) {
      // Without the check the server still skips duplicates on import; the preview just cannot show them.
      setError(apiError(e, tr("Could not check the rows for duplicates; they will still be checked when imported.")));
      setRows(parsed.rows.map((r) => ({ ...r, selected: autoSelect(r, minScore) })));
    } finally {
      setChecking(false);
    }
  }

  function selectByScore(min: number) {
    setMinScore(min);
    setRows((list) => list?.map((r) => ({ ...r, selected: autoSelect(r, min) })) ?? null);
  }

  const update = (key: number, change: (r: Row) => Row) => setRows((list) => list?.map((r) => (r.key === key ? change(r) : r)) ?? null);
  const chosen = rows?.filter((r) => r.selected) ?? [];
  const counts = (rows ?? []).reduce((acc, r) => {
    const v = r.check?.verdict ?? "New";
    acc[v] = (acc[v] ?? 0) + 1;
    return acc;
  }, {} as Record<string, number>);

  async function doImport() {
    if (!rows) return;
    setError("");
    const outcome: Outcome = { created: 0, audited: 0, problems: [] };
    // Rows the preview already ruled out are part of the report too.
    for (const r of rows) {
      if (r.check && (r.check.verdict === "Duplicate" || r.check.verdict === "Invalid"))
        outcome.problems.push({ line: r.line, name: r.item.name || tr("(no name)"), reason: r.check.reason ? trServer(r.check.reason) : r.check.verdict });
    }
    setProgress({ done: 0, total: chosen.length });
    for (let start = 0; start < chosen.length; start += IMPORT_CHUNK) {
      const part = chosen.slice(start, start + IMPORT_CHUNK);
      try {
        const res = await prospectsService.importMany(part.map((r) => ({ ...r.item, allowDuplicate: r.check?.verdict === "PossibleDuplicate" })));
        outcome.created += res.created;
        outcome.audited += res.audited;
        for (const s of res.skipped) {
          const r = part[s.index];
          outcome.problems.push({ line: r?.line ?? 0, name: s.name, reason: trServer(s.reason) });
        }
      } catch (e) {
        // One failed part does not undo the parts already saved; its rows go to the report.
        const reason = apiError(e, tr("This part of the file could not be imported."));
        for (const r of part) outcome.problems.push({ line: r.line, name: r.item.name || tr("(no name)"), reason });
      }
      setProgress({ done: Math.min(start + IMPORT_CHUNK, chosen.length), total: chosen.length });
    }
    outcome.problems.sort((a, b) => a.line - b.line);
    setProgress(null);
    setResult(outcome);
    if (outcome.created > 0) onImported();
  }

  const activeGroups = groups.filter((g) => g.isActive);
  const busy = checking || progress !== null;

  return (
    <div className="bg-white border border-indigo-100 rounded-xl p-4 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-sm font-semibold text-gray-900">{tr("Import a research list (CSV)")}</h3>
        <button onClick={onClose} className="p-1 rounded hover:bg-gray-100" aria-label={tr("Close")}><X className="w-4 h-4" /></button>
      </div>

      {result ? (
        <div className="space-y-2 text-sm">
          <p className="inline-flex items-center gap-1.5 text-emerald-700">
            <CheckCircle2 className="w-4 h-4" /> {tr("Added {n} business{audited}.|Added {n} businesses{audited}.", { n: result.created, audited: result.audited > 0 && `, ${tr("{audited} sites checked", { audited: result.audited })}` })}
          </p>
          {result.problems.length > 0 && (
            <div className="space-y-1">
              <div className="flex flex-wrap items-center gap-3">
                <p className="text-gray-700">{tr("Not imported: {n}", { n: result.problems.length })}</p>
                <button onClick={() => downloadReport(result.problems, fileName)}
                  className="inline-flex items-center gap-1 text-xs text-indigo-600 hover:underline">
                  <Download className="w-3.5 h-3.5" /> {tr("Download report (CSV)")}
                </button>
              </div>
              <ul className="max-h-60 overflow-y-auto list-none text-gray-600 space-y-0.5">
                {result.problems.map((s, i) => (
                  <li key={i}><span className="text-gray-400">{tr("Line {line}:", { line: s.line })}</span> <span dir="auto">{s.name}</span> — {s.reason}</li>
                ))}
              </ul>
            </div>
          )}
          <button onClick={onClose} className="px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700">{tr("Done")}</button>
        </div>
      ) : (
        <>
          <p className="text-xs text-gray-500">
            {tr("Columns: Name (required), Group, Phone, Website, Address, City, Score, Language, Source, Notes. Rating, Reviews, Pain zones, Strengths, Offer and First step go into the notes. Instagram/Facebook become the social link; booking pages (calmark, smartor) are noted, not checked as the business's site. Website “—” means you looked and found no site; an empty cell means nobody looked yet. Save the file as CSV UTF-8.")}
          </p>
          <label className={`inline-flex items-center gap-2 px-3 py-2 text-sm rounded-lg border border-dashed border-gray-300 ${busy ? "opacity-60" : "cursor-pointer hover:bg-gray-50"}`}>
            {checking ? <Loader2 className="w-4 h-4 animate-spin" /> : <FileUp className="w-4 h-4" />}
            {checking ? tr("Checking for duplicates…") : fileName || tr("Choose a CSV file")}
            <input type="file" accept=".csv,text/csv,.txt" className="hidden" disabled={busy}
              onChange={(e) => { const f = e.target.files?.[0]; if (f) load(f); e.target.value = ""; }} />
          </label>

          {rows && (
            <>
              <div className="flex flex-wrap items-center gap-3 text-sm">
                <label className="inline-flex items-center gap-1.5 text-gray-700">
                  {tr("Select score ≥")}
                  <input type="number" min={0} max={100} value={minScore} onChange={(e) => selectByScore(Number(e.target.value) || 0)}
                    className="w-16 px-2 py-1 text-sm border border-gray-200 rounded-lg" />
                </label>
                <button onClick={() => setRows(rows.map((r) => ({ ...r, selected: autoSelect(r, 0) })))} className="text-indigo-600 hover:underline">{tr("All new")}</button>
                <button onClick={() => setRows(rows.map((r) => ({ ...r, selected: false })))} className="text-indigo-600 hover:underline">{tr("None")}</button>
                <span className="text-gray-500">{tr("{n} of {n2} selected", { n: chosen.length, n2: rows.length })}</span>
              </div>
              {(counts.Duplicate || counts.PossibleDuplicate || counts.Invalid) && (
                <p className="text-xs text-gray-600">
                  {[
                    counts.Duplicate && tr("{Duplicate} already in the list", { Duplicate: counts.Duplicate }),
                    counts.PossibleDuplicate && tr("{PossibleDuplicate} possible duplicates — not selected, tick the ones that are really different businesses", { PossibleDuplicate: counts.PossibleDuplicate }),
                    counts.Invalid && tr("{Invalid} with errors", { Invalid: counts.Invalid }),
                  ].filter(Boolean).join(" · ")}
                </p>
              )}

              <div className="overflow-x-auto border border-gray-100 rounded-lg max-h-[60vh] overflow-y-auto">
                <table className="w-full text-sm">
                  <thead className="bg-gray-50 text-xs text-gray-500 sticky top-0">
                    <tr>
                      <th className="p-2 w-8"></th>
                      <th className="p-2 text-start">{tr("Line")}</th>
                      <th className="p-2 text-start">{tr("Score")}</th>
                      <th className="p-2 text-start">{tr("Business")}</th>
                      <th className="p-2 text-start">{tr("Group")}</th>
                      <th className="p-2 text-start">{tr("Phone")}</th>
                      <th className="p-2 text-start">{tr("Site / page")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((r) => {
                      const v = r.check?.verdict;
                      return (
                        <tr key={r.key} className={`border-t border-gray-100 align-top ${r.selected ? "" : "opacity-60"}`}>
                          <td className="p-2">
                            <input type="checkbox" checked={r.selected} disabled={!selectable(r) || busy}
                              onChange={(e) => update(r.key, (x) => ({ ...x, selected: e.target.checked }))} />
                          </td>
                          <td className="p-2 text-xs text-gray-400">{r.line}</td>
                          <td className="p-2">
                            {r.item.score != null && (
                              <span className={`px-1.5 py-0.5 rounded text-xs font-semibold ${scoreStyle(r.item.score)}`}>{r.item.score}</span>
                            )}
                          </td>
                          <td className="p-2 text-gray-900">
                            <span dir="auto">{r.item.name || tr("(no name)")}</span>
                            {r.item.language === "ru" && <span className="ms-1 text-xs text-gray-400">{tr("RU")}</span>}
                            {v && v !== "New" && (
                              <span className={`block text-xs ${v === "PossibleDuplicate" ? "text-amber-700" : v === "Invalid" ? "text-red-600" : "text-gray-500"}`}>
                                {r.check?.reason && trServer(r.check.reason)}
                              </span>
                            )}
                          </td>
                          <td className="p-2">
                            <select value={r.item.groupId ?? ""} title={r.groupText ? tr("In the file: {groupText}", { groupText: r.groupText }) : undefined} disabled={busy}
                              onChange={(e) => update(r.key, (x) => ({ ...x, item: { ...x.item, groupId: e.target.value || null } }))}
                              className={`px-2 py-1 text-xs border rounded-lg bg-white ${r.item.groupId ? "border-gray-200" : "border-amber-300"}`}>
                              {activeGroups.map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
                              <option value="">{tr("No group")}</option>
                            </select>
                          </td>
                          <td className="p-2 text-gray-600 whitespace-nowrap">{r.item.phone ?? "—"}</td>
                          <td className="p-2 text-gray-600">
                            {r.item.website ?? (r.item.socialUrl ? tr("social page") : r.item.noWebsite ? tr("none found") : tr("not checked"))}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              <button onClick={doImport} disabled={busy || chosen.length === 0}
                className="inline-flex items-center gap-1.5 px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
                {progress && <Loader2 className="w-4 h-4 animate-spin" />}
                {progress
                  ? tr("Importing {done} of {total}… (sites are checked too)", { done: progress.done, total: progress.total })
                  : tr("Import {n}", { n: chosen.length })}
              </button>
            </>
          )}
        </>
      )}
      {error && <p className="text-sm text-red-700">{error}</p>}
    </div>
  );
}
