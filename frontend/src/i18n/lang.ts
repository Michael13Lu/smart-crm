/** Languages of the interface. The choice lives in a cookie of the browser. */
export type Lang = "en" | "ru" | "he";

export const LANG_COOKIE = "lang";

export const LANGS: { code: Lang; label: string }[] = [
  { code: "ru", label: "Русский" },
  { code: "en", label: "English" },
  { code: "he", label: "עברית" },
];

export const dirOf = (lang: Lang) => (lang === "he" ? "rtl" : "ltr");

export function savedLang(): Lang {
  const saved = document.cookie.match(new RegExp(`(?:^|; )${LANG_COOKIE}=(\\w+)`))?.[1];
  return LANGS.find((l) => l.code === saved)?.code ?? "en";
}

/** Runs before the page is painted: LanguageProvider removes the waiting mark when the page is in the saved language. */
export const LANG_SCRIPT = `(function(d){var m=d.cookie.match(/(?:^|; )${LANG_COOKIE}=(ru|he)/);if(m){var h=d.documentElement;h.lang=m[1];h.dir=m[1]==="he"?"rtl":"ltr";h.dataset.langWait=""}})(document)`;
