"use client";

import { useState } from "react";
import { ExternalLink, Loader2, Sparkles } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import {
  addressService, duplicateConflict, isIsrael, prospectsService, type Prospect, type ScoreSuggestion, type ProspectGroup, type ProspectLanguage, type ProspectStatus, type SaveProspect,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { COUNTRIES, STATUS_LABEL, STATUSES } from "./constants";
import { useSuggestions } from "./useSuggestions";
import { SuggestInput } from "./SuggestInput";

/** The street part of "סוקולוב 12" — suggestions stop once a house number is typed. */
const streetPart = (address: string) => (/\d/.test(address) ? "" : address.trim());

interface Props {
  prospect?: Prospect;
  /** All groups; archived ones are offered only to a business already in them. */
  groups: ProspectGroup[];
  /** Preselected group for a new business (the filter the user is looking at). */
  defaultGroupId?: string;
  /** A new business found in a Google search: only its place ID is kept from Google. */
  placeId?: string;
  /** The city the user searched in (the user's own words, not Google's). */
  defaultCity?: string;
  /** The country the user searched in. */
  defaultCountry?: string;
  /** What the user searched for, e.g. "רופא שיניים" (their own words): goes into the notes. */
  searchedFor?: string;
  /** What Google shows for the place: shown as grey hints only, never saved (Google's terms). */
  googleHint?: { name: string; address?: string | null; mapsUrl?: string | null };
  onSaved: (p: Prospect) => void;
  onCancel: () => void;
}

/** Add or edit a business. The site is checked by the server when it is new or changed. */
export function ProspectForm({ prospect, groups, defaultGroupId, placeId, defaultCity, defaultCountry, searchedFor, googleHint, onSaved, onCancel }: Props) {
  useLang();
  const [f, setF] = useState<SaveProspect>({
    name: prospect?.name ?? "",
    groupId: prospect ? prospect.groupId ?? null : defaultGroupId ?? groups.find((g) => g.isActive)?.id ?? null,
    country: prospect?.country ?? (defaultCountry || "Israel"),
    city: prospect?.city ?? defaultCity ?? "",
    address: prospect?.address ?? "",
    phone: prospect?.phone ?? "",
    website: prospect?.website ?? "",
    email: prospect?.email ?? "",
    socialUrl: prospect?.socialUrl ?? "",
    contactPerson: prospect?.contactPerson ?? "",
    language: prospect?.language ?? "he",
    source: prospect?.source ?? "Google Maps",
    notes: prospect?.notes ?? (searchedFor ? tr("Found in a Google search: {searchedFor}{x}.", { searchedFor, x: defaultCity ? `, ${defaultCity}` : "" }) : ""),
    problem: prospect?.problem ?? "",
    offer: prospect?.offer ?? "",
    status: prospect?.status,
    nextContactAt: prospect?.nextContactAt ?? null,
    score: prospect?.score ?? null,
    scoreNeed: prospect?.scoreNeed ?? null,
    scoreValue: prospect?.scoreValue ?? null,
    scoreReach: prospect?.scoreReach ?? null,
    rating: prospect?.rating ?? null,
    reviewCount: prospect?.reviewCount ?? null,
    placeId: prospect ? undefined : placeId ?? null,
  });
  const [suggestion, setSuggestion] = useState<ScoreSuggestion | null>(null);
  const [suggesting, setSuggesting] = useState(false);
  // Without a site address: did the user look for a site and find none, and where?
  const [noWebsite, setNoWebsite] = useState(prospect?.websiteState === "NotFound");
  const [searchedIn, setSearchedIn] = useState(prospect?.websiteSearchNote ?? "");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const set = <K extends keyof SaveProspect>(k: K, v: SaveProspect[K]) => setF((x) => ({ ...x, [k]: v }));
  // City suggestions for Israel and the other listed countries; street suggestions for Israel only.
  const inIsrael = isIsrael(f.country);
  const cityText = (f.city ?? "").trim();
  const street = streetPart(f.address ?? "");
  const cities = useSuggestions(`${f.country ?? ""}|${cityText}`,
    () => (cityText.length >= 2 ? addressService.cities(cityText, f.country ?? undefined) : null));
  const streets = useSuggestions(`${inIsrael}|${cityText}|${street}`,
    () => (inIsrael && cityText.length >= 2 && street.length >= 2 ? addressService.streets(cityText, street) : null));
  const hasSite = !!f.website?.trim();
  // Characteristics with points count the need: here only the two other parts can be set
  const counted = prospect?.points?.need != null ? prospect.points : null;
  const parts = [f.scoreNeed, f.scoreValue, f.scoreReach];
  const allParts = parts.every((x) => x != null);
  // Same weights as the server: need 50%, value 30%, reach 20%.
  const total = allParts ? Math.round((f.scoreNeed! * 50 + f.scoreValue! * 30 + f.scoreReach! * 20) / 100) : null;
  const num = (v: string, max: number) => (v === "" ? null : Math.max(0, Math.min(max, Number(v))));

  async function suggest() {
    if (!prospect) return;
    setSuggesting(true);
    setError("");
    try {
      const s = await prospectsService.scoreSuggestion(prospect.id);
      setSuggestion(s);
      setF((x) => ({
        ...x,
        scoreNeed: counted ? x.scoreNeed ?? null : s.need.value ?? x.scoreNeed ?? null,
        scoreValue: s.value.value ?? x.scoreValue ?? null,
        scoreReach: s.reach.value ?? x.scoreReach ?? null,
      }));
    } catch (e) {
      setError(apiError(e, tr("Could not suggest a score.")));
    } finally {
      setSuggesting(false);
    }
  }

  async function save(e: React.FormEvent) {
    e.preventDefault();
    setSaving(true);
    setError("");
    const body: SaveProspect = {
      ...f,
      country: isIsrael(f.country) ? null : f.country!.trim(),
      noWebsite: hasSite ? null : noWebsite,
      noWebsiteSource: !hasSite && noWebsite ? searchedIn.trim() || null : null,
    };
    const send = (b: SaveProspect) => (prospect ? prospectsService.update(prospect.id, b) : prospectsService.create(b));
    try {
      onSaved(await send(body));
    } catch (err) {
      // A business that only looks like one in the list (a branch, a shared call-centre phone): the user decides.
      const dup = duplicateConflict(err);
      if (dup?.possible && window.confirm(tr("{message}.\n\nSave it as a separate business anyway?", { message: dup.message }))) {
        try {
          onSaved(await send({ ...body, allowDuplicate: true }));
        } catch (err2) {
          setError(apiError(err2, tr("Could not save the business.")));
        }
      } else {
        setError(apiError(err, tr("Could not save the business.")));
      }
    } finally {
      setSaving(false);
    }
  }

  const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-indigo-500";
  const label = "block text-xs font-medium text-gray-600 mb-1";
  const field = (key: keyof SaveProspect, title: string, placeholder = "", type = "text") => (
    <div>
      <label className={label}>{title}</label>
      <input type={type} className={input} placeholder={placeholder} value={(f[key] as string | undefined) ?? ""}
        onChange={(e) => set(key, e.target.value as never)} dir="auto" />
    </div>
  );
  const hint = !prospect ? googleHint : undefined;

  return (
    <form onSubmit={save} className="bg-white border border-gray-100 rounded-xl p-4 space-y-4">
      {placeId && !prospect && (
        <div className="text-xs text-gray-600 bg-sky-50 border border-sky-100 rounded-lg px-3 py-2 space-y-1">
          <p>
            {tr("Linked to the Google place, so a later search shows it as “in the list”. Your own search (city, what you looked for, group) is filled in. Google’s terms do not allow saving its data, so its name and address are only grey hints in the fields: type the name as the business writes it, and add the phone and site from its sign, site, a call or a visit.")}
          </p>
          {hint?.mapsUrl && (
            <a href={hint.mapsUrl} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 text-indigo-700 hover:underline">
              <ExternalLink className="w-3.5 h-3.5" /> {tr("Open it on Google Maps to see the phone and site")}
            </a>
          )}
        </div>
      )}
      <div className="grid gap-3 sm:grid-cols-2">
        <div>
          <label className={label}>{tr("Business name *")}</label>
          <input required className={input} value={f.name} onChange={(e) => set("name", e.target.value)} autoFocus dir="auto"
            placeholder={hint?.name ?? ""} />
        </div>
        <div>
          <label className={label}>{tr("Group")}</label>
          <select className={input} value={f.groupId ?? ""} onChange={(e) => set("groupId", e.target.value || null)}>
            {groups.filter((g) => g.isActive || g.id === prospect?.groupId).map((g) => (
              <option key={g.id} value={g.id}>{g.name}{g.isActive ? "" : ` ${tr("(archived)")}`}</option>
            ))}
            <option value="">{tr("No group")}</option>
          </select>
        </div>
        <div>
          {field("website", tr("Website"), "example.co.il")}
          {!hasSite && (
            <div className="mt-1.5 space-y-1.5">
              <label className="inline-flex items-center gap-1.5 text-xs text-gray-600">
                <input type="checkbox" checked={noWebsite} onChange={(e) => setNoWebsite(e.target.checked)} />
                {tr("No website — I looked and found none")}
              </label>
              {noWebsite && (
                <input className={input} placeholder={tr("Where you looked: Google Maps, Google search…")} value={searchedIn}
                  onChange={(e) => setSearchedIn(e.target.value)} />
              )}
            </div>
          )}
        </div>
        {field("phone", tr("Phone"), "050-1234567")}
        <div className="grid grid-cols-2 gap-3">
          <div>
            <label className={label}>{tr("Country")}</label>
            <input className={input} list="prospect-countries" value={f.country ?? ""} onChange={(e) => set("country", e.target.value)} />
            <datalist id="prospect-countries">{COUNTRIES.map((c) => <option key={c} value={c}>{tr(c)}</option>)}</datalist>
          </div>
          <div>
            <label className={label}>{tr("City")}</label>
            <SuggestInput className={input} placeholder={inIsrael ? "ראשון לציון" : ""} dir="auto"
              value={f.city ?? ""} onChange={(v) => set("city", v)}
              suggestions={cities.map((c) => ({ value: c.name, hint: c.nameEn }))} />
          </div>
        </div>
        {field("contactPerson", tr("Contact person"), tr("Owner or manager"))}
        {field("email", tr("Email"), "", "email")}
        {field("socialUrl", tr("Instagram / Facebook"), "https://instagram.com/…")}
        <div>
          <label className={label}>{tr("Address")}</label>
          <SuggestInput className={input} dir="auto"
            placeholder={hint?.address ?? (inIsrael ? tr("Street and number") : "")}
            value={f.address ?? ""} onChange={(v) => set("address", v)}
            suggestions={streets.map((s) => ({ value: s }))} />
          {inIsrael && !cityText && <p className="mt-1 text-[11px] text-gray-400">{tr("Choose the city first to get street suggestions.")}</p>}
        </div>
        {field("source", tr("Found on"), tr("Google Maps, B144, Facebook…"))}
        <div>
          <label className={label}>{tr("Message language")}</label>
          <select className={input} value={f.language} onChange={(e) => set("language", e.target.value as ProspectLanguage)}>
            <option value="he">עברית</option>
            <option value="ru">Русский</option>
            <option value="en">English</option>
          </select>
        </div>
        <div className="grid grid-cols-2 gap-3">
          <div>
            <label className={label}>{tr("Google rating")}</label>
            <input type="number" min={0} max={5} step={0.1} className={input} placeholder="4.8"
              value={f.rating ?? ""} onChange={(e) => set("rating", num(e.target.value, 5))} />
          </div>
          <div>
            <label className={label}>{tr("Reviews")}</label>
            <input type="number" min={0} className={input} placeholder="120"
              value={f.reviewCount ?? ""} onChange={(e) => set("reviewCount", e.target.value === "" ? null : Math.max(0, Math.round(Number(e.target.value))))} />
          </div>
        </div>
        {prospect && (
          <div>
            <label className={label}>{tr("Stage")}</label>
            <select className={input} value={f.status} onChange={(e) => set("status", e.target.value as ProspectStatus)}>
              {STATUSES.map((s) => <option key={s} value={s}>{tr(STATUS_LABEL[s])}</option>)}
            </select>
          </div>
        )}
        {prospect && (
          <div>
            <label className={label}>{tr("Next contact")}</label>
            <input type="date" className={input} value={f.nextContactAt ? f.nextContactAt.slice(0, 10) : ""}
              onChange={(e) => set("nextContactAt", e.target.value ? `${e.target.value}T06:00:00Z` : null)} />
          </div>
        )}
      </div>
      {/* The score: three separate questions instead of one guess */}
      <div className="border border-gray-100 rounded-lg p-3 space-y-2 bg-gray-50/50">
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-xs font-medium text-gray-700">{tr("Score (0–100)")}</span>
          <span className="text-xs text-gray-500">{tr("need 50% · can pay 30% · reach 20%")}</span>
          {prospect && (
            <button type="button" onClick={suggest} disabled={suggesting}
              className="ms-auto inline-flex items-center gap-1 px-2.5 py-1 text-xs rounded-lg border border-indigo-200 text-indigo-700 hover:bg-indigo-50 disabled:opacity-60"
              title={tr("Fills the parts from the saved card: site check, group, reviews, phone")}>
              {suggesting ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Sparkles className="w-3.5 h-3.5" />} {tr("Suggest")}
            </button>
          )}
        </div>
        <div className="grid gap-3 sm:grid-cols-4">
          {([["scoreNeed", tr("Need"), tr("No site, no booking…"), suggestion?.need],
             ["scoreValue", tr("Can pay"), tr("Kind of business, reviews"), suggestion?.value],
             ["scoreReach", tr("Reach"), tr("Mobile, contact person"), suggestion?.reach]] as const).map(([key, title, hint, part]) => (
            <div key={key}>
              <label className={label} title={hint}>{title}</label>
              <input type="number" min={0} max={100} className={input} disabled={!!counted && key === "scoreNeed"}
                placeholder={counted && key !== "scoreNeed" ? tr("{x} (worked out)", { x: key === "scoreValue" ? counted.value : counted.reach }) : hint}
                title={counted && key === "scoreNeed" ? tr("Counted from the characteristics with points") : undefined}
                value={(counted && key === "scoreNeed" ? counted.need : f[key]) ?? ""} onChange={(e) => set(key, num(e.target.value, 100))} />
              {part && (
                <ul className="mt-1 space-y-0.5 text-[11px] text-gray-500">
                  {part.reasons.map((r) => <li key={r}>• {trServer(r)}</li>)}
                </ul>
              )}
            </div>
          ))}
          <div>
            <label className={label}>{tr("Total")}</label>
            {counted ? (
              <div className="px-3 py-2 text-sm font-semibold text-gray-800" title={tr("Counted by the system when you save")}>
                {Math.round((counted.need! * 50 + (f.scoreValue ?? counted.value) * 30 + (f.scoreReach ?? counted.reach) * 20) / 100)}
              </div>
            ) : allParts ? (
              <div className="px-3 py-2 text-sm font-semibold text-gray-800">{total}</div>
            ) : (
              <input type="number" min={0} max={100} className={input} placeholder={tr("Or type one number")}
                value={f.score ?? ""} onChange={(e) => set("score", num(e.target.value, 100))} />
            )}
          </div>
        </div>
      </div>
      <div className="grid sm:grid-cols-2 gap-3">
        <div>
          <label className={label}>{tr("Problem")}</label>
          <textarea rows={2} maxLength={1000} className={input} value={f.problem ?? ""} onChange={(e) => set("problem", e.target.value)}
            placeholder={tr("What they visibly lack: no online booking, calls only…")} />
        </div>
        <div>
          <label className={label}>{tr("What to offer")}</label>
          <textarea rows={2} maxLength={1000} className={input} value={f.offer ?? ""} onChange={(e) => set("offer", e.target.value)}
            placeholder={tr("Your idea for this business (drafted messages still use the group's offer)")} />
        </div>
      </div>
      <div>
        <label className={label}>{tr("Notes")}</label>
        <textarea rows={3} className={input} value={f.notes ?? ""} onChange={(e) => set("notes", e.target.value)}
          placeholder={tr("What you saw, who you talked to, what they need…")} />
      </div>
      {error && <p className="text-sm text-red-700">{error}</p>}
      <div className="flex items-center gap-2">
        <button type="submit" disabled={saving}
          className="inline-flex items-center gap-1.5 px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
          {saving && <Loader2 className="w-4 h-4 animate-spin" />}
          {saving ? (f.website ? tr("Saving and checking the site…") : tr("Saving…")) : tr("Save")}
        </button>
        <button type="button" onClick={onCancel} className="px-4 py-2 text-sm rounded-lg text-gray-600 hover:bg-gray-100">{tr("Cancel")}</button>
      </div>
    </form>
  );
}
