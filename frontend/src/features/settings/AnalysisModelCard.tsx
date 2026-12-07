"use client";

import { useEffect, useState } from "react";
import { CheckCircle2, Loader2, Sparkles } from "lucide-react";
import { findWorkService, type AnalysisSettings } from "@/services/findWork.service";
import { apiError } from "@/services/projects.service";

/**
 * The signed-in user's models for "Check the order" in Find work: the main model and a fallback
 * that answers when the main one is out of its free limit or fails. The list comes from Groq.
 */
export function AnalysisModelCard() {
  const [s, setS] = useState<AnalysisSettings | null>(null);
  const [model, setModel] = useState("");
  const [useFallback, setUseFallback] = useState(true);
  const [fallback, setFallback] = useState("");
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState("");

  function show(x: AnalysisSettings) {
    setS(x);
    setModel(x.model ?? "");
    setUseFallback(x.useFallback);
    setFallback(x.fallbackModel ?? "");
  }

  useEffect(() => {
    findWorkService.analysisSettings().then(show)
      .catch((err) => setError(apiError(err, "Could not load the model settings.")));
  }, []);

  async function save(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    setSaved(false);
    try {
      show(await findWorkService.saveAnalysisSettings(model, useFallback, fallback));
      setSaved(true);
    } catch (err) {
      setError(apiError(err, "Could not save the model settings."));
    } finally {
      setBusy(false);
    }
  }

  // The saved choice stays in the list even if Groq stops offering it, so the form shows what is saved
  const options = (extra: string[]) => [...new Set([...(s?.models ?? []), ...extra.filter(Boolean)])].sort();
  const main = model || s?.defaultModel || "";
  const input = "w-full px-3.5 py-2.5 rounded-xl border border-gray-200 text-sm bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:bg-gray-50";
  const label = "block text-sm font-medium text-gray-700 mb-1.5";
  return (
    <form onSubmit={save} className="bg-white rounded-2xl border border-gray-100 shadow-sm p-6">
      <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900 mb-1">
        <Sparkles className="w-4 h-4 text-violet-500" /> Model for “Check the order”
      </h2>
      <p className="text-sm text-gray-500 mb-4">
        The language model that reads a listing in Find work. The models run on Groq; on its free tier each model has
        its own limit. If the main model is out of its limit or fails, the fallback model answers instead, and the check
        says so.
      </p>

      {!s && !error && <Loader2 className="w-4 h-4 animate-spin text-gray-400" />}

      {s && (
        <div className="space-y-4">
          {!s.configured && (
            <p className="text-sm text-amber-700 bg-amber-50 rounded-xl px-3 py-2">
              Not set up on the server yet: an administrator adds GROQ_API_KEY in the hosting settings. The list of
              models appears after that.
            </p>
          )}
          {s.configured && s.models.length === 0 && (
            <p className="text-sm text-amber-700 bg-amber-50 rounded-xl px-3 py-2">
              Groq did not send its list of models just now: the saved choice is kept. Try again later.
            </p>
          )}
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label className={label} htmlFor="analysis-model">Main model</label>
              <select id="analysis-model" className={input} value={model} disabled={s.models.length === 0}
                onChange={(e) => { setModel(e.target.value); setSaved(false); }}>
                <option value="">Default ({s.defaultModel})</option>
                {options([s.model ?? ""]).filter((m) => m !== s.defaultModel || model === m).map((m) => <option key={m} value={m}>{m}</option>)}
              </select>
            </div>
            <div>
              <label className={label} htmlFor="analysis-fallback">Fallback model</label>
              <select id="analysis-fallback" className={input} value={fallback} disabled={!useFallback || s.models.length === 0}
                onChange={(e) => { setFallback(e.target.value); setSaved(false); }}>
                <option value="">Automatic{s.defaultFallbackModel && model === (s.model ?? "") ? ` (${s.defaultFallbackModel})` : ""}</option>
                {options([s.fallbackModel ?? ""]).filter((m) => m !== main).map((m) => <option key={m} value={m}>{m}</option>)}
              </select>
            </div>
          </div>
          <label className="flex items-center gap-2 text-sm text-gray-800">
            <input type="checkbox" checked={useFallback} onChange={(e) => { setUseFallback(e.target.checked); setSaved(false); }} />
            When the main model is out of its limit or fails, ask the fallback model
          </label>
          <div className="flex items-center gap-3">
            <button type="submit" disabled={busy}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium disabled:opacity-60">
              {busy && <Loader2 className="w-4 h-4 animate-spin" />} Save
            </button>
            {saved && (
              <span className="inline-flex items-center gap-1 text-sm text-emerald-700">
                <CheckCircle2 className="w-4 h-4" /> Saved
              </span>
            )}
          </div>
        </div>
      )}

      {error && <p className="text-xs text-red-600 mt-3">{error}</p>}
    </form>
  );
}
