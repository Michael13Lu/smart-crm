"use client";

import { LANGS } from "@/i18n/lang";
import { tr, useLang } from "@/lib/i18n";

/** Three languages side by side, each named in itself, so that it is found even when the page is in a language one cannot read. */
export function LanguageSwitcher({ dark = false, className = "" }: { dark?: boolean; className?: string }) {
  const { lang, setLang } = useLang();
  const chosen = dark ? "bg-slate-700 text-white" : "bg-white text-indigo-700 shadow-sm";
  const other = dark ? "text-slate-400 hover:text-slate-200" : "text-gray-600 hover:text-gray-900";
  return (
    <div role="group" aria-label={tr("Language")} dir="ltr" className={`flex rounded-lg p-0.5 ${dark ? "bg-slate-800" : "bg-gray-200"} ${className}`}>
      {LANGS.map((l) => (
        <button key={l.code} type="button" lang={l.code} aria-pressed={lang === l.code} onClick={() => setLang(l.code)}
          className={`flex-1 rounded-md px-1.5 py-1.5 text-xs font-medium transition-colors ${lang === l.code ? chosen : other}`}>
          {l.label}
        </button>
      ))}
    </div>
  );
}
