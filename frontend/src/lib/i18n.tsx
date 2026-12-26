"use client";

import { createContext, Fragment, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { dirOf, LANG_COOKIE, savedLang, type Lang } from "@/i18n/lang";

/**
 * Interface language. The English text itself is the key: tr("Save") gives "Сохранить" or "שמירה",
 * and a text without a translation stays English. Dictionaries are in src/i18n, `npm run i18n` finds what they miss.
 *
 *   tr("Delete “{name}”?", { name })         values
 *   tr("{n} order|{n} orders", { n })        plural forms: one|other in English and Hebrew, one|few|many in Russian
 *   msg("Today")                             marks a text of a constant; the component that shows it calls tr(label)
 *
 * A component that shows texts calls useLang(), so that it is drawn again when the language changes.
 * What the user writes, and texts prepared for an AI assistant, are not translated.
 */
export type Dictionary = Record<string, string>;
type Params = Record<string, string | number | boolean | null | undefined>;
interface Language { lang: Lang; dict: Dictionary; setLang: (lang: Lang) => void }

const EMPTY: Dictionary = {};
const loaded: Partial<Record<Lang, Promise<Dictionary>>> = {};
/** Only the chosen language is downloaded. */
function load(lang: Lang): Promise<Dictionary> {
  return (loaded[lang] ??= lang === "ru" ? import("@/i18n/ru").then((m) => m.ru)
    : lang === "he" ? import("@/i18n/he").then((m) => m.he) : Promise.resolve(EMPTY));
}

/** The language of the component being drawn; useLang() sets it. */
const active: { lang: Lang; dict: Dictionary } = { lang: "en", dict: EMPTY };
function activate(lang: Lang, dict: Dictionary) {
  active.lang = lang;
  active.dict = dict;
}

const LanguageContext = createContext<Language>({ lang: "en", dict: EMPTY, setLang: () => {} });

/**
 * The pages are built once, in English, for everybody. LANG_SCRIPT sets the direction and hides the page before it is painted,
 * and the provider shows it as soon as the dictionary is here: no English flashes by.
 */
export function LanguageProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<{ lang: Lang; dict: Dictionary }>({ lang: "en", dict: EMPTY });
  activate(state.lang, state.dict);

  const show = useCallback((lang: Lang, dict: Dictionary) => {
    setState({ lang, dict });
    document.documentElement.lang = lang;
    document.documentElement.dir = dirOf(lang);
  }, []);

  useEffect(() => {
    const lang = savedLang();
    // Without the dictionary (no connection) the page is still usable, in English
    load(lang).then((dict) => show(lang, dict), () => show("en", EMPTY))
      .then(() => { delete document.documentElement.dataset.langWait; });
  }, [show]);

  const value = useMemo(() => ({
    ...state,
    setLang(lang: Lang) {
      load(lang).then((dict) => {
        document.cookie = `${LANG_COOKIE}=${lang}; path=/; max-age=31536000; samesite=lax`;
        show(lang, dict);
      }, () => { delete loaded[lang]; });
    },
  }), [state, show]);
  return <LanguageContext.Provider value={value}>{children}</LanguageContext.Provider>;
}

export function useLang() {
  const value = useContext(LanguageContext);
  activate(value.lang, value.dict);
  return value;
}

/** Marks a text for translation where it cannot be translated yet: a constant outside a component. */
export const msg = <T extends string>(text: T): T => text;

const plurals: Partial<Record<Lang, Intl.PluralRules>> = {};
function pluralForm(text: string, count: number): string {
  const forms = text.split("|");
  const rule = (plurals[active.lang] ??= new Intl.PluralRules(active.lang)).select(count);
  return forms[Math.min(rule === "one" ? 0 : rule === "few" ? 1 : forms.length - 1, forms.length - 1)];
}

export function tr(text: string, params?: Params): string {
  let out = active.dict[text] ?? text;
  if (!params) return out;
  if (out.includes("|")) out = pluralForm(out, Number(params.n ?? Object.values(params).find((v) => typeof v === "number") ?? 0));
  return out.replace(/\{(\w+)\}/g, (whole, name: string) => {
    if (!(name in params)) return whole;
    const value = params[name];
    return value == null || typeof value === "boolean" ? "" : String(value);
  });
}

export const hasTranslation = (text: string) => Object.hasOwn(active.dict, text);

/** The same with elements among the values: trNodes("Press {start}", { start: <b>Start</b> }). */
export function trNodes(text: string, params: Record<string, ReactNode>): ReactNode {
  return (active.dict[text] ?? text).split(/\{(\w+)\}/).map((part, i) => (i % 2 ? <Fragment key={i}>{params[part]}</Fragment> : part));
}

/** Keeps "900–1,200 ₪", "-26%" or "17:00–23:00" in one piece, left to right, inside a Hebrew line. */
export const ltr = (text: string) => (active.lang === "he" ? `\u2066${text}\u2069` : text);

/** The locale for dates and numbers; in English each place keeps its own format. */
export const locale = (english = "en-GB") => (active.lang === "ru" ? "ru-RU" : active.lang === "he" ? "he-IL" : english);
