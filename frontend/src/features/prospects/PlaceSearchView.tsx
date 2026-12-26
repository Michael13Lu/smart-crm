"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, Ban, CheckCircle2, ExternalLink, Link2, Loader2, Plus, Search } from "lucide-react";
import { msg, tr, trNodes, useLang } from "@/lib/i18n";
import { trServer } from "@/lib/serverText";
import {
  addressService, isIsrael, placesService, prospectGroupsService, type PlaceResult, type PlacesStatus, type ProspectGroup,
} from "@/services/prospects.service";
import { apiError } from "@/services/projects.service";
import { useAuth } from "@/lib/auth-context";
import { ProspectForm } from "./ProspectForm";
import { COUNTRIES } from "./constants";
import { useSuggestions } from "./useSuggestions";
import { SuggestInput } from "./SuggestInput";

const input = "w-full px-3 py-2 text-sm border border-gray-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";
const label = "block text-xs font-medium text-gray-600 mb-1";
const btn = "inline-flex items-center gap-1 px-2.5 py-1.5 text-xs rounded-lg";

/** Words that work as Google queries (Hebrew finds more in Israel). */
const TYPE_HINTS = [
  "רופא שיניים", "מרפאת שיניים", "מספרה", "קוסמטיקאית", "מכון יופי", "סטודיו לפילאטיס", "חדר כושר",
  "פיזיותרפיה", "מוסך", "פחחות", "רואה חשבון", "עורך דין", "וטרינר",
  "dentist", "beauty salon", "car repair", "accountant",
];

const TYPE_LABEL: Record<string, string> = {
  dentist: msg("Dentist"), dental_clinic: msg("Dental clinic"), beauty_salon: msg("Beauty salon"), hair_salon: msg("Hair salon"),
  barber_shop: msg("Barber"), car_repair: msg("Car repair"), accounting: msg("Accounting"), lawyer: msg("Lawyer"), gym: msg("Gym"),
  physiotherapist: msg("Physiotherapist"), veterinary_care: msg("Veterinary"), spa: msg("Spa"), doctor: msg("Doctor"),
};

/** What was searched: the user's own words, kept for "More" and for the add form. */
type Query = { type: string; city: string; country: string; language: string };

/**
 * City + kind of business → what Google knows, each marked new / in the list / maybe in the list / asked not to be contacted.
 * Google's terms: the results are only shown here and dropped; "Add" keeps just the place ID, and the details come
 * from the business itself.
 */
export function PlaceSearchView() {
  useLang();
  const { isManager } = useAuth();
  const [status, setStatus] = useState<PlacesStatus | null>(null);
  const [groups, setGroups] = useState<ProspectGroup[]>([]);
  const [type, setType] = useState("");
  const [city, setCity] = useState("");
  const [country, setCountry] = useState("Israel");
  const [language, setLanguage] = useState("he");
  const [groupId, setGroupId] = useState("");
  /** The search the results belong to: "More" must repeat it exactly, whatever is typed since. */
  const [asked, setAsked] = useState<Query | null>(null);
  const [results, setResults] = useState<PlaceResult[] | null>(null);
  const [next, setNext] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [adding, setAdding] = useState<string | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let cancelled = false;
    Promise.all([placesService.status(), prospectGroupsService.list()])
      .then(([s, g]) => {
        if (cancelled) return;
        setStatus(s);
        setGroups(g);
        setGroupId(g.find((x) => x.isActive)?.id ?? "");
      })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not load the search."))); });
    return () => { cancelled = true; };
  }, []);

  async function run(q: Query, pageToken: string | null) {
    setBusy(pageToken ? "more" : "search");
    setError("");
    try {
      const page = await placesService.search({ ...q, pageToken });
      setAsked(q);
      setResults((old) => (pageToken ? [...(old ?? []), ...page.results] : page.results));
      setNext(page.nextPageToken);
      setStatus(page.usage);
      if (!pageToken) setAdding(null);
    } catch (e) {
      setError(apiError(e, tr("The search failed.")));
      placesService.status().then(setStatus).catch(() => {});
    } finally {
      setBusy(null);
    }
  }

  async function link(r: PlaceResult) {
    if (!r.prospectId) return;
    setBusy(r.placeId);
    setError("");
    try {
      await placesService.link(r.prospectId, r.placeId);
      update(r.placeId, { state: "InList", reason: null });
    } catch (e) {
      setError(apiError(e, tr("Could not link.")));
    } finally {
      setBusy(null);
    }
  }

  function update(placeId: string, patch: Partial<PlaceResult>) {
    setResults((list) => (list ?? []).map((x) => (x.placeId === placeId ? { ...x, ...patch } : x)));
  }

  // City suggestions: Israel from its official register, the other listed countries from the bundled city list.
  const inIsrael = isIsrael(country);
  const cityText = city.trim();
  const cities = useSuggestions(`${country}|${cityText}`,
    () => (cityText.length >= 2 ? addressService.cities(cityText, country) : null));

  const leftToday = status ? Math.max(0, status.dailyLimit - status.today) : 0;
  const counts = results && {
    new: results.filter((r) => r.state === "New").length,
    inList: results.filter((r) => r.state === "InList").length,
    maybe: results.filter((r) => r.state === "MaybeInList").length,
    refused: results.filter((r) => r.state === "DoNotContact").length,
  };

  return (
    <div className="space-y-4 max-w-5xl">
      <Link href="/prospects" className="inline-flex items-center gap-1 text-sm text-gray-500 hover:text-indigo-600">
        <ArrowLeft className="rtl:-scale-x-100 w-4 h-4" /> {tr("All businesses")}
      </Link>

      {status && !status.configured && (
        <div className="bg-amber-50 border border-amber-100 rounded-xl px-4 py-3 text-sm text-amber-900 space-y-1">
          <p className="font-medium">{tr("Google search is not turned on yet.")}</p>
          <p>{trNodes("It needs a Google Cloud project with billing, “Places API (New)” enabled, a key limited to that API, and a daily quota. The key goes into the server’s environment as {key}, never into the CRM itself.", { key: <code className="text-xs">GOOGLE_PLACES_API_KEY</code> })}</p>
        </div>
      )}

      <form onSubmit={(e) => { e.preventDefault(); const q = { type: type.trim(), city: city.trim(), country: country.trim(), language }; if (q.type && q.city) run(q, null); }}
        className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
        <div className="grid gap-3 sm:grid-cols-7">
          <div className="sm:col-span-2">
            <label className={label}>{tr("What kind of business")}</label>
            <input className={input} list="place-types" value={type} onChange={(e) => setType(e.target.value)} placeholder="רופא שיניים" dir="auto" required />
            <datalist id="place-types">{TYPE_HINTS.map((t) => <option key={t} value={t} />)}</datalist>
          </div>
          <div>
            <label className={label}>{tr("Country")}</label>
            <input className={input} list="search-countries" value={country} onChange={(e) => setCountry(e.target.value)} />
            <datalist id="search-countries">{COUNTRIES.map((c) => <option key={c} value={c}>{tr(c)}</option>)}</datalist>
          </div>
          <div className="sm:col-span-2">
            <label className={label}>{tr("City")}</label>
            <SuggestInput className={input} value={city} onChange={setCity} placeholder={inIsrael ? "חולון" : ""} dir="auto" required
              suggestions={cities.map((c) => ({ value: c.name, hint: c.nameEn }))} />
          </div>
          <div>
            <label className={label}>{tr("Results in")}</label>
            <select className={input} value={language} onChange={(e) => setLanguage(e.target.value)}>
              <option value="he">עברית</option>
              <option value="en">English</option>
              <option value="ru">Русский</option>
            </select>
          </div>
          <div className="flex items-end">
            <button type="submit" disabled={busy !== null || !status?.configured || leftToday === 0}
              className="w-full inline-flex items-center justify-center gap-1.5 px-4 py-2 text-sm rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-60">
              {busy === "search" ? <Loader2 className="w-4 h-4 animate-spin" /> : <Search className="w-4 h-4" />} {tr("Search")}
            </button>
          </div>
        </div>
        {status && (
          <p className="text-xs text-gray-500">
            {tr("Google requests: today {today} of {dailyLimit} · this month {month} of {monthlyLimit}. Each search or “More” is one request (up to 20 businesses); the limits keep it inside Google’s free allowance.", { today: status.today, dailyLimit: status.dailyLimit, month: status.month, monthlyLimit: status.monthlyLimit })}{" "}
            <Link href="/settings" className="text-indigo-600 hover:underline">{tr("Limits and spend in Settings")}</Link>
          </p>
        )}
        {status?.warnings.map((w) => (
          <p key={w} className="text-xs text-amber-900 bg-amber-50 border border-amber-100 rounded-lg px-3 py-2">{trServer(w)}</p>
        ))}
      </form>

      {error && <p className="text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>}

      {results && (
        <section className="bg-white border border-gray-100 rounded-xl p-4 space-y-3">
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
            <h2 className="text-sm font-semibold text-gray-900">{tr("{n} found", { n: results.length })}</h2>
            {counts && (
              <span className="text-xs text-gray-500">
                {tr("{new} new · {inList} in the list · {maybe} maybe in the list · {refused} asked not to be contacted", { new: counts.new, inList: counts.inList, maybe: counts.maybe, refused: counts.refused })}
              </span>
            )}
            {isManager && (
              <label className="ms-auto inline-flex items-center gap-1.5 text-xs text-gray-600">
                {tr("Add to group")}
                <select className="px-2 py-1 text-xs border border-gray-200 rounded-lg bg-white" value={groupId} onChange={(e) => setGroupId(e.target.value)}>
                  {groups.filter((g) => g.isActive).map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
                  <option value="">{tr("No group")}</option>
                </select>
              </label>
            )}
            {/* Google's attribution: always visible, in the same box as the results. */}
            <span className="text-xs font-medium text-gray-600" translate="no">Google Maps</span>
          </div>

          {results.length === 0 ? (
            <p className="text-sm text-gray-500">{tr("Google found nothing. Try other words or the city name in Hebrew.")}</p>
          ) : (
            <ul className="divide-y divide-gray-50">
              {results.map((r) => (
                <li key={r.placeId} className="py-2.5 space-y-2">
                  <div className="flex flex-wrap items-start gap-2">
                    <div className="flex-1 min-w-[240px]">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="text-sm font-medium text-gray-900" dir="auto">{r.name}</span>
                        {r.primaryType && <span className="text-[11px] px-1.5 py-0.5 rounded bg-gray-100 text-gray-600">{tr(TYPE_LABEL[r.primaryType]) ?? r.primaryType.replace(/_/g, " ")}</span>}
                        {r.businessStatus && r.businessStatus !== "OPERATIONAL" && (
                          <span className="text-[11px] px-1.5 py-0.5 rounded bg-gray-200 text-gray-700">
                            {r.businessStatus === "CLOSED_PERMANENTLY" ? tr("Closed for good") : tr("Closed for now")}
                          </span>
                        )}
                        <StateBadge r={r} />
                      </div>
                      {r.address && <p className="text-xs text-gray-500" dir="auto">{r.address}</p>}
                      {r.reason && r.state !== "InList" && <p className="text-xs text-gray-500">{trServer(r.reason)}</p>}
                    </div>
                    <div className="flex flex-wrap items-center gap-1">
                      {r.mapsUrl && (
                        <a href={r.mapsUrl} target="_blank" rel="noopener noreferrer" className={`${btn} text-gray-600 hover:bg-gray-100`}>
                          <ExternalLink className="w-3.5 h-3.5" /> Google Maps
                        </a>
                      )}
                      {r.prospectId && (
                        <Link href={`/prospects/${r.prospectId}`} className={`${btn} text-indigo-700 hover:bg-indigo-50`}>
                          {tr("Open “{prospectName}”", { prospectName: r.prospectName })}
                        </Link>
                      )}
                      {isManager && r.state === "MaybeInList" && (
                        <button onClick={() => link(r)} disabled={busy !== null} className={`${btn} border border-indigo-200 text-indigo-700 hover:bg-indigo-50`}
                          title={tr("It is the same business: remember this Google place for it")}>
                          {busy === r.placeId ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Link2 className="w-3.5 h-3.5" />} {tr("Same business")}
                        </button>
                      )}
                      {isManager && (r.state === "New" || r.state === "MaybeInList") && adding !== r.placeId && (
                        <button onClick={() => setAdding(r.placeId)} className={`${btn} bg-indigo-600 text-white hover:bg-indigo-700`}>
                          <Plus className="w-3.5 h-3.5" /> {r.state === "MaybeInList" ? tr("Different — add") : tr("Add")}
                        </button>
                      )}
                    </div>
                  </div>
                  {adding === r.placeId && (
                    <ProspectForm groups={groups} defaultGroupId={groupId || undefined} placeId={r.placeId} defaultCity={asked?.city} defaultCountry={asked?.country}
                      searchedFor={asked?.type} googleHint={{ name: r.name, address: r.address, mapsUrl: r.mapsUrl }}
                      onCancel={() => setAdding(null)}
                      onSaved={(p) => { setAdding(null); update(r.placeId, { state: "InList", prospectId: p.id, prospectName: p.name, reason: null }); }} />
                  )}
                </li>
              ))}
            </ul>
          )}

          {next && asked && (
            <button onClick={() => run(asked, next)} disabled={busy !== null || leftToday === 0}
              className={`${btn} border border-gray-200 text-gray-700 hover:bg-gray-50 disabled:opacity-60`}>
              {busy === "more" && <Loader2 className="w-3.5 h-3.5 animate-spin" />} {tr("More (one more request)")}
            </button>
          )}
        </section>
      )}
    </div>
  );
}

function StateBadge({ r }: { r: PlaceResult }) {
  useLang();
  switch (r.state) {
    case "New":
      return <span className="text-[11px] px-1.5 py-0.5 rounded bg-emerald-50 text-emerald-700">{tr("New")}</span>;
    case "InList":
      return <span className="inline-flex items-center gap-1 text-[11px] px-1.5 py-0.5 rounded bg-indigo-50 text-indigo-700"><CheckCircle2 className="w-3 h-3" /> {tr("In the list")}</span>;
    case "MaybeInList":
      return <span className="text-[11px] px-1.5 py-0.5 rounded bg-amber-50 text-amber-800">{tr("Maybe in the list")}</span>;
    case "DoNotContact":
      return <span className="inline-flex items-center gap-1 text-[11px] px-1.5 py-0.5 rounded bg-red-50 text-red-700"><Ban className="w-3 h-3" /> {tr("Do not contact")}</span>;
  }
}
