"use client";

import { Karantina, Rubik } from "next/font/google";
import { HeartPulse, House, MessageCircle, Phone, Scissors, Star, UtensilsCrossed, Wrench, Zap } from "lucide-react";
import type { DemoAccent, DemoContent, DemoIcon } from "./types";
import { PostArt } from "./PostArt";
import { PHONE_PATTERN, ReadyMessage, WriteBar, useCallNotice, useRequest } from "./request";

const rubik = Rubik({ subsets: ["hebrew", "cyrillic", "latin"], display: "swap" });
const poster = Karantina({ subsets: ["hebrew", "latin"], weight: "700", display: "swap" });

const ICONS: Record<DemoIcon, React.ComponentType<{ className?: string }>> = {
  bolt: Zap, wrench: Wrench, scissors: Scissors, health: HeartPulse, food: UtensilsCrossed, home: House, star: Star,
};

/** Accent, its light shade, and the dark that goes with it. */
const COLORS: Record<DemoAccent, [string, string, string]> = {
  amber: ["#fbbf24", "#fef3c7", "#0f172a"],
  blue: ["#60a5fa", "#dbeafe", "#0b1736"],
  emerald: ["#34d399", "#d1fae5", "#06281f"],
  rose: ["#fb7185", "#ffe4e6", "#2a0f1c"],
  violet: ["#a78bfa", "#ede9fe", "#1c1236"],
};

function colorsOf(c: DemoContent) {
  const [accent, soft, ink] = COLORS[c.accent];
  return { "--a": accent, "--a-soft": soft, "--ink": ink } as React.CSSProperties;
}

const GREEN = "inline-flex min-h-13 items-center justify-center gap-2.5 bg-[#25d366] px-6 py-3 text-base font-semibold text-[#06281a] transition hover:brightness-95";

/**
 * The example page of a business, as a tradesman's printed poster: flat accent color, a huge narrow headline, and the request as a paper order slip.
 * Sizes follow the page's own width (container queries), so the preview in the CRM shows a phone and a computer truthfully.
 */
export function DemoPage({ content: c }: { content: DemoContent }) {
  const { box, ...q } = useRequest(c);
  const { t, r, set } = q;
  const { call, notice } = useCallNotice(t.call);
  const Icon = ICONS[c.icon];
  // The poster face has no Cyrillic: Russian keeps the text face, a size smaller
  const wide = c.language === "ru";
  const display = wide ? "font-extrabold tracking-tight" : poster.className;
  const h1 = wide ? "text-4xl leading-[1.05] @3xl:text-6xl" : "text-[4.1rem] leading-[.86] @3xl:text-[7.5rem] @3xl:leading-[.82]";
  const h2 = wide ? "text-3xl @3xl:text-5xl" : "text-6xl leading-none @3xl:text-8xl";
  const line = "mt-1 w-full border-0 border-b-2 border-slate-400 bg-transparent px-0 py-2 text-base text-slate-900 placeholder:text-slate-500 focus:border-slate-900 focus:outline-none focus-visible:bg-[var(--a-soft)]";
  // One post is shown large with its drawing, the rest are plain text
  const first = c.posts.find((p) => p.art === "before_after") ?? c.posts[0];
  const posts = c.posts.filter((p) => p !== first);

  return (
    <div lang={c.language} dir={c.language === "he" ? "rtl" : "ltr"} className={`theme-light @container relative min-h-full bg-white text-slate-900 ${rubik.className}`} style={colorsOf(c)}>
      <p className="px-4 py-1.5 text-center text-xs text-white" style={{ background: "var(--ink)" }}>{t.badge}</p>

      <header style={{ background: "var(--a)", color: "var(--ink)" }}>
        <div className="mx-auto max-w-6xl px-5 pb-10 @3xl:px-10 @3xl:pb-16">
          <div className="flex items-center justify-between gap-4 border-b-2 border-current py-3">
            <span className="flex min-w-0 items-center gap-2 font-bold"><Icon className="h-5 w-5 shrink-0" /> <span className="truncate">{c.businessName}</span></span>
            {c.phone && <button type="button" onClick={call} className="inline-flex min-h-11 shrink-0 items-center gap-2 font-bold"><Phone className="h-4 w-4" /> <span dir="ltr">{c.phone}</span></button>}
          </div>
          <div className="grid gap-7 pt-7 @4xl:grid-cols-[1.2fr_1fr] @4xl:gap-14 @4xl:pt-12">
            <div>
              <h1 className={`text-balance break-words ${display} ${h1}`}>{c.headline}</h1>
              {c.about && <p className="mt-5 hidden max-w-lg whitespace-pre-line text-lg leading-relaxed @4xl:block">{c.about}</p>}
              {c.area && <p className="mt-3 text-lg font-bold @4xl:mt-5">{c.area}</p>}
            </div>

            <div ref={box} className="self-start bg-white p-5 text-slate-900 @3xl:p-7"
              style={{ maskImage: "radial-gradient(circle at 10px 0, transparent 5px, #000 5.5px)", maskSize: "20px 100%", maskRepeat: "repeat-x", paddingTop: "1.75rem" }}>
              {q.ready ? <ReadyMessage q={q} button={GREEN} /> : (
                <form onSubmit={q.submit}>
                  <h2 className="text-xl font-bold">{t.title}</h2>
                  {q.services.length > 0 && (
                    <div role="group" aria-label={t.service} className="mt-3 flex flex-wrap gap-2">
                      {q.services.map((s, i) => {
                        const on = r.service === s.title;
                        return (
                          <button key={i} type="button" aria-pressed={on} onClick={() => set({ service: on ? "" : s.title })}
                            className={`min-h-10 max-w-full break-words border-2 px-3 py-1 text-sm font-medium transition ${on ? "text-white" : "border-slate-300 hover:border-slate-900"}`}
                            style={on ? { background: "var(--ink)", borderColor: "var(--ink)" } : undefined}>{s.title}</button>
                        );
                      })}
                    </div>
                  )}
                  <label className="mt-4 block text-sm font-medium text-slate-700">{t.details}
                    <textarea rows={2} maxLength={500} placeholder={t.detailsHint} value={r.details} onChange={(e) => set({ details: e.target.value })} className={`${line} resize-none`} />
                  </label>
                  <div className="mt-3 grid grid-cols-2 gap-5">
                    <label className="block text-sm font-medium text-slate-700">{t.name}
                      <input required pattern=".*\S.*" maxLength={60} autoComplete="name" value={r.name} onChange={(e) => set({ name: e.target.value })} className={line} />
                    </label>
                    <label className="block text-sm font-medium text-slate-700">{t.phone}
                      <input required type="tel" dir="ltr" pattern={PHONE_PATTERN} title={t.phoneHint} maxLength={25} autoComplete="tel" value={r.phone}
                        onChange={(e) => set({ phone: e.target.value })} className={`${line} ${c.language === "he" ? "text-right" : ""}`} />
                    </label>
                  </div>
                  <button type="submit" className={`${GREEN} mt-5 w-full`}><MessageCircle className="h-5 w-5" /> {t.submit}</button>
                </form>
              )}
            </div>
            {c.about && <p className="whitespace-pre-line leading-relaxed @4xl:hidden">{c.about}</p>}
          </div>
        </div>
      </header>

      {q.services.length > 0 && (
        <section className="mx-auto max-w-6xl px-5 py-14 @3xl:px-10 @3xl:py-24">
          <h2 className={`${display} ${h2}`}>{t.services}</h2>
          <ul className="mt-6 border-t-2 border-slate-900 @3xl:mt-10">
            {q.services.map((s, i) => (
              <li key={i} className="grid gap-1 border-b border-slate-300 py-4 @3xl:grid-cols-[1fr_1.4fr_auto] @3xl:items-baseline @3xl:gap-8 @3xl:py-5">
                <h3 className="break-words text-xl font-bold @3xl:text-2xl">{s.title}</h3>
                <p className="leading-relaxed text-slate-600">{s.text}</p>
                <button type="button" onClick={() => q.open(s.title)} aria-label={`${t.ask}: ${s.title}`} className="min-h-11 justify-self-start font-medium underline decoration-2 underline-offset-4" style={{ textDecorationColor: "var(--a)" }}>{t.ask}</button>
              </li>
            ))}
          </ul>
        </section>
      )}

      {c.posts.length > 0 && (
        <section className="text-white" style={{ background: "var(--ink)" }}>
          <div className="mx-auto max-w-6xl px-5 py-14 @3xl:px-10 @3xl:py-24">
            <h2 className={`${display} ${h2}`} style={{ color: "var(--a)" }}>{t.feed}</h2>
            {first && (
              <article className="mt-8 grid gap-5 @3xl:grid-cols-[1.4fr_1fr] @3xl:items-end @3xl:gap-10">
                <div className="aspect-[4/3] overflow-hidden"><PostArt art={first.art} icon={Icon} before={t.before} after={t.after} /></div>
                <div>
                  {first.label && <h3 className="text-2xl font-bold">{first.label}</h3>}
                  <p className="mt-2 whitespace-pre-line text-lg leading-relaxed text-white/85">{first.text}</p>
                </div>
              </article>
            )}
            <div className="mt-10 gap-10 @2xl:columns-2">
              {posts.map((p, i) => (
                <article key={i} className="mb-8 break-inside-avoid border-t-2 pt-4" style={{ borderColor: "var(--a)" }}>
                  {p.label && <h3 className="text-xl font-bold">{p.label}</h3>}
                  <p className="mt-2 whitespace-pre-line break-words leading-relaxed text-white/85">{p.text}</p>
                </article>
              ))}
            </div>
          </div>
        </section>
      )}

      {c.steps.length > 0 && (
        <section className="mx-auto max-w-6xl px-5 py-14 @3xl:px-10 @3xl:py-24">
          <h2 className={`${display} ${h2}`}>{t.steps}</h2>
          <ol className="mt-8 grid gap-6 @3xl:auto-cols-fr @3xl:grid-flow-col @3xl:gap-10">
            {c.steps.map((s, i) => (
              <li key={i} className="flex items-baseline gap-4 @3xl:block">
                <span className={`${display} ${h2}`} style={{ WebkitTextStroke: "2px var(--ink)", color: "var(--a)" }}>{i + 1}</span>
                <span className="block min-w-0 break-words text-xl font-medium @3xl:mt-3">{s}</span>
              </li>
            ))}
          </ol>
        </section>
      )}

      <footer className="py-14" style={{ background: "var(--a)", color: "var(--ink)" }}>
        <div className="mx-auto max-w-6xl px-5 @3xl:px-10">
          {c.phone && <button type="button" onClick={call} dir="ltr" className={`block ${display} ${wide ? "text-4xl @3xl:text-7xl" : "text-7xl leading-none @3xl:text-9xl"}`}>{c.phone}</button>}
          <div className="hidden @4xl:block"><button type="button" onClick={() => q.open()} className={`${GREEN} mt-6`}><MessageCircle className="h-5 w-5" /> {t.write}</button></div>
          <p className="mt-6 text-sm">{t.footer}</p>
        </div>
      </footer>
      <WriteBar q={q} button={GREEN} />
      {notice}
    </div>
  );
}
