"use client";

import { useEffect, useRef, useState } from "react";
import { Check, ChevronDown } from "lucide-react";
import { LANGS } from "@/i18n/lang";
import { tr, useLang } from "@/lib/i18n";

/** EN / RU / HE in the corner; the list names each language in itself, so that it is found even when the page cannot be read. */
export function LanguageMenu() {
  const { lang, setLang } = useLang();
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;
    function onDown(e: MouseEvent) {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false);
    }
    function onKey(e: KeyboardEvent) { if (e.key === "Escape") setOpen(false); }
    document.addEventListener("mousedown", onDown);
    document.addEventListener("keydown", onKey);
    return () => { document.removeEventListener("mousedown", onDown); document.removeEventListener("keydown", onKey); };
  }, [open]);

  return (
    <div ref={ref} className="relative">
      <button type="button" onClick={() => setOpen((o) => !o)} aria-expanded={open} aria-label={`${tr("Language")}: ${lang.toUpperCase()}`} title={tr("Language")}
        className="flex h-8 items-center gap-0.5 rounded-lg border border-gray-200 bg-white ps-2 pe-1 text-xs font-semibold text-gray-700 transition-colors hover:border-indigo-300 hover:text-indigo-700">
        {lang.toUpperCase()} <ChevronDown className={`h-3.5 w-3.5 text-gray-400 transition-transform ${open ? "rotate-180" : ""}`} />
      </button>
      {open && (
        <ul className="absolute end-0 top-full z-50 mt-2 w-40 rounded-xl border border-gray-200 bg-white p-1.5 shadow-lg">
          {LANGS.map((l) => (
            <li key={l.code}>
              <button type="button" lang={l.code} aria-current={lang === l.code} onClick={() => { setLang(l.code); setOpen(false); }}
                className={`flex w-full items-center gap-2.5 rounded-lg px-2 py-2 text-sm ${lang === l.code ? "bg-indigo-50 text-indigo-700" : "text-gray-700 hover:bg-gray-50"}`}>
                <span className={`flex h-6 w-8 shrink-0 items-center justify-center rounded-md text-[11px] font-semibold ${lang === l.code ? "bg-indigo-600 text-white" : "bg-gray-100 text-gray-600"}`}>{l.code.toUpperCase()}</span>
                {l.label}
                {lang === l.code && <Check className="ms-auto h-4 w-4 shrink-0" />}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
