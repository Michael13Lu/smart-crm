"use client";

import { useEffect, useState } from "react";
import { CheckCircle2, Loader2, Sparkles } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { findWorkService, type AnalysisLanguage, type AnalysisSettings } from "@/services/findWork.service";
import { apiError } from "@/services/projects.service";

const LANGUAGES: { value: AnalysisLanguage; label: string }[] = [
  { value: "ru", label: "Русский" },
  { value: "en", label: "English" },
  { value: "he", label: "עברית" },
];

/** A fallback option's value: the provider and the model, so a model of the other provider can be chosen. */
const pair = (provider: string, model: string) => `${provider}|${model}`;

/**
 * The signed-in user's "Check the order" settings in Find work: the provider (Groq by default, or Gemini), its model,
 * a fallback model of either provider that answers when the main one is out of its free limit or fails, and the
 * language the check is written in. The model lists come from the providers.
 */
export function AnalysisModelCard() {
  useLang();
  const [s, setS] = useState<AnalysisSettings | null>(null);
  const [provider, setProvider] = useState("groq");
  const [model, setModel] = useState("");
  const [useFallback, setUseFallback] = useState(true);
  const [fallback, setFallback] = useState("");
  const [language, setLanguage] = useState<AnalysisLanguage>("ru");
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState("");

  function show(x: AnalysisSettings) {
    setS(x);
    setProvider(x.provider);
    setModel(x.model ?? "");
    setUseFallback(x.useFallback);
    setFallback(x.fallbackModel ? pair(x.fallbackProvider ?? x.provider, x.fallbackModel) : "");
    setLanguage(x.language);
  }

  useEffect(() => {
    findWorkService.analysisSettings().then(show)
      .catch((err) => setError(apiError(err, tr("Could not load the model settings."))));
  }, []);

  async function save(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    setSaved(false);
    const [fallbackProvider, fallbackModel] = fallback ? fallback.split("|") : ["", ""];
    try {
      show(await findWorkService.saveAnalysisSettings({ provider, model, useFallback, fallbackProvider, fallbackModel, language }));
      setSaved(true);
    } catch (err) {
      setError(apiError(err, tr("Could not save the model settings.")));
    } finally {
      setBusy(false);
    }
  }

  const changed = () => setSaved(false);
  const current = s?.providers.find((p) => p.id === provider);
  // The saved choice stays in the list even if the provider stops offering it, so the form shows what is saved
  const savedModel = s && s.provider === provider ? s.model ?? "" : "";
  const models = current ? [...new Set([...current.models, savedModel].filter(Boolean))].sort() : [];
  const main = pair(provider, model || current?.defaultModel || "");
  const automatic = s && s.provider === provider && model === (s.model ?? "") && s.defaultFallbackModel
    ? ` (${s.providers.find((p) => p.id === s.defaultFallbackProvider)?.name ?? ""} ${s.defaultFallbackModel})`
    : "";
  const input = "w-full px-3.5 py-2.5 rounded-xl border border-gray-200 text-sm bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:bg-gray-50";
  const label = "block text-sm font-medium text-gray-700 mb-1.5";
  return (
    <form onSubmit={save} className="bg-white rounded-2xl border border-gray-100 shadow-sm p-6">
      <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900 mb-1">
        <Sparkles className="w-4 h-4 text-violet-500" /> {tr("Model for “Check the order”")}
      </h2>
      <p className="text-sm text-gray-500 mb-4">
        {tr("The language model that reads a listing in Find work. Groq and Gemini are used on their free tiers, where each model has its own limit. If the main model is out of its limit or fails, the fallback model (of either provider) answers instead, and the check says so. The scores and the verdict are counted by the CRM from what the model found, so the same listing gets the same numbers.")}
      </p>

      {!s && !error && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}

      {s && current && (
        <div className="space-y-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label className={label} htmlFor="analysis-provider">{tr("Provider")}</label>
              <select id="analysis-provider" className={input} value={provider}
                onChange={(e) => { setProvider(e.target.value); setModel(""); changed(); }}>
                {s.providers.map((p) => (
                  <option key={p.id} value={p.id} disabled={!p.configured && p.id !== s.provider}>
                    {p.name}{p.id === s.providers[0].id ? ` ${tr("(default)")}` : ""}{p.configured ? "" : ` — ${tr("not set up")}`}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label className={label} htmlFor="analysis-language">{tr("Language of the check")}</label>
              <select id="analysis-language" className={input} value={language}
                onChange={(e) => { setLanguage(e.target.value as AnalysisLanguage); changed(); }}>
                {LANGUAGES.map((l) => <option key={l.value} value={l.value}>{l.label}</option>)}
              </select>
            </div>
          </div>

          {!current.configured && (
            <p className="text-sm text-amber-700 bg-amber-50 rounded-xl px-3 py-2">
              {tr("{name} is not set up on the server yet: an administrator adds {keyVariable} in the hosting settings. Its models appear after that.", { name: current.name, keyVariable: current.keyVariable })}
            </p>
          )}
          {s.providers.filter((p) => !p.configured && p.id !== provider).map((p) => (
            <p key={p.id} className="text-xs text-gray-500">
              {tr("{name} can be added: an administrator adds {keyVariable} in the hosting settings.", { name: p.name, keyVariable: p.keyVariable })}
            </p>
          ))}
          {current.configured && current.models.length === 0 && (
            <p className="text-sm text-amber-700 bg-amber-50 rounded-xl px-3 py-2">
              {tr("{name} did not send its list of models just now: the saved choice is kept. Try again later.", { name: current.name })}
            </p>
          )}
          {provider === "gemini" && (
            <p className="text-xs text-gray-500">
              {tr("On Gemini's free tier Google may use what is sent to improve its products (the listings are public job posts). A model that needs billing answers with an error, and the fallback answers instead.")}
            </p>
          )}

          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label className={label} htmlFor="analysis-model">{tr("Main model")}</label>
              <select id="analysis-model" className={input} value={model} disabled={models.length === 0}
                onChange={(e) => { setModel(e.target.value); changed(); }}>
                <option value="">{tr("Default ({defaultModel})", { defaultModel: current.defaultModel })}</option>
                {models.filter((m) => m !== current.defaultModel || model === m).map((m) => <option key={m} value={m}>{m}</option>)}
              </select>
            </div>
            <div>
              <label className={label} htmlFor="analysis-fallback">{tr("Fallback model")}</label>
              <select id="analysis-fallback" className={input} value={fallback} disabled={!useFallback}
                onChange={(e) => { setFallback(e.target.value); changed(); }}>
                <option value="">{tr("Automatic{automatic}", { automatic })}</option>
                {s.providers.filter((p) => p.configured || (s.fallbackProvider === p.id && s.fallbackModel)).map((p) => (
                  <optgroup key={p.id} label={p.name}>
                    {[...new Set([...p.models, ...(s.fallbackProvider === p.id && s.fallbackModel ? [s.fallbackModel] : [])])].sort()
                      .filter((m) => pair(p.id, m) !== main)
                      .map((m) => <option key={m} value={pair(p.id, m)}>{m}</option>)}
                  </optgroup>
                ))}
              </select>
            </div>
          </div>
          <label className="flex items-center gap-2 text-sm text-gray-800">
            <input type="checkbox" checked={useFallback} onChange={(e) => { setUseFallback(e.target.checked); changed(); }} />
            {tr("When the main model is out of its limit or fails, ask the fallback model")}
          </label>
          <div className="flex items-center gap-3">
            <button type="submit" disabled={busy || !current.configured}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-60">
              {busy && <Loader2 className="w-4 h-4 animate-spin" />} {tr("Save")}
            </button>
            {saved && (
              <span className="inline-flex items-center gap-1 text-sm text-emerald-700">
                <CheckCircle2 className="w-4 h-4" /> {tr("Saved")}
              </span>
            )}
          </div>
        </div>
      )}

      {error && <p className="text-xs text-red-600 mt-3">{error}</p>}
    </form>
  );
}
