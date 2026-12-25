"use client";

import { useEffect, useRef, useState } from "react";
import { Rubik } from "next/font/google";
import {
  Bookmark, CheckCircle2, ClipboardList, Heart, HeartPulse, House, Info, MapPin, MessageCircle, Phone, Scissors, Send, Star, UtensilsCrossed, Wrench, Zap,
} from "lucide-react";
import type { DemoAccent, DemoContent, DemoIcon, DemoLanguage } from "./types";
import { PostArt } from "./PostArt";
import { RequestForm, requestTitle } from "./RequestForm";

const rubik = Rubik({ subsets: ["hebrew", "cyrillic", "latin"], display: "swap" });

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

const TEXTS: Record<DemoLanguage, Record<"badge" | "whatsapp" | "call" | "services" | "feed" | "feedNote" | "steps" | "ready" | "before" | "after" | "inactive" | "footer", string>> = {
  he: {
    badge: "דף לדוגמה, העסק אינו אמיתי", whatsapp: "שלחו הודעה בוואטסאפ", call: "התקשרו", services: "במה אפשר לעזור", feed: "מהעמוד שלנו",
    feedNote: "כך נראים הפוסטים בפייסבוק ובאינסטגרם", steps: "איך זה עובד", ready: "צריכים עזרה? דברו איתנו", before: "לפני", after: "אחרי",
    inactive: "זו רק דוגמה. בדף האמיתי הכפתור יפתח שיחה עם העסק.", footer: "זהו דף לדוגמה. כך יכול להיראות הדף של העסק שלכם.",
  },
  ru: {
    badge: "Страница-пример, бизнес вымышленный", whatsapp: "Написать в WhatsApp", call: "Позвонить", services: "Чем можем помочь", feed: "Наша лента",
    feedNote: "Так выглядят посты в Facebook и Instagram", steps: "Как это работает", ready: "Нужна помощь? Напишите нам", before: "До", after: "После",
    inactive: "Это только пример. На настоящей странице кнопка откроет разговор с бизнесом.", footer: "Это страница-пример. Так может выглядеть страница вашего бизнеса.",
  },
  en: {
    badge: "Example page, not a real business", whatsapp: "Message on WhatsApp", call: "Call", services: "How we can help", feed: "From our page",
    feedNote: "This is how posts look on Facebook and Instagram", steps: "How it works", ready: "Need help? Talk to us", before: "Before", after: "After",
    inactive: "This is only an example. On the real page this button opens a chat with the business.", footer: "This is an example page. Your business's page could look like this.",
  },
};

/**
 * The example page of an invented business. Its layout follows the width of its own box (container queries),
 * so the CRM's preview shows a phone and a computer truthfully. The buttons only explain that this is an example;
 * the request form shows the WhatsApp message it makes.
 */
export function DemoPage({ content: c }: { content: DemoContent }) {
  const [notice, setNotice] = useState(0);
  const request = useRef<HTMLElement>(null);
  const t = TEXTS[c.language];
  const Icon = ICONS[c.icon];
  const [accent, soft, ink] = COLORS[c.accent];

  useEffect(() => {
    if (!notice) return;
    const timer = setTimeout(() => setNotice(0), 4500);
    return () => clearTimeout(timer);
  }, [notice]);

  const inactive = () => setNotice((n) => n + 1);
  const whatsapp = (
    <button type="button" onClick={inactive}
      className="inline-flex min-h-13 items-center justify-center gap-2.5 rounded-2xl bg-[#25d366] px-6 py-3.5 text-base font-semibold text-[#06281a] shadow-lg transition hover:-translate-y-0.5 hover:shadow-xl active:translate-y-0">
      <MessageCircle className="h-5 w-5" /> {t.whatsapp}
    </button>
  );
  const heading = "text-3xl font-bold tracking-tight text-slate-900 @3xl:text-4xl";

  return (
    <div lang={c.language} dir={c.language === "he" ? "rtl" : "ltr"} className={`@container relative min-h-full bg-white text-slate-800 ${rubik.className}`}
      style={{ "--a": accent, "--a-soft": soft, "--ink": ink } as React.CSSProperties}>
      <p className="flex items-center justify-center gap-1.5 px-4 py-2 text-center text-xs font-medium" style={{ background: accent, color: ink }}>
        <Info className="h-3.5 w-3.5 shrink-0" /> {t.badge}
      </p>

      <header className="relative overflow-hidden text-white" style={{ background: ink }}>
        <div aria-hidden className="absolute -top-40 end-[-6rem] h-[30rem] w-[30rem] rounded-full opacity-30" style={{ background: accent, filter: "blur(110px)" }} />
        <div aria-hidden className="absolute inset-0 opacity-[.07]" style={{ backgroundImage: "radial-gradient(#fff 1px, transparent 1px)", backgroundSize: "22px 22px" }} />
        <div className="relative mx-auto max-w-6xl px-5 pb-16 pt-6 @3xl:px-10 @3xl:pb-24">
          <div className="flex items-center gap-3">
            <span className="flex h-11 w-11 items-center justify-center rounded-2xl" style={{ background: accent, color: ink }}><Icon className="h-6 w-6" /></span>
            <span className="min-w-0 break-words text-lg font-semibold">{c.businessName}</span>
          </div>
          <div className="mt-12 grid items-center gap-12 @4xl:mt-16 @4xl:grid-cols-[1.25fr_1fr]">
            <div>
              {c.area && (
                <p className="inline-flex items-center gap-1.5 rounded-full border border-white/20 bg-white/10 px-3.5 py-1.5 text-sm"><MapPin className="h-4 w-4" style={{ color: accent }} /> {c.area}</p>
              )}
              <h1 className="mt-5 text-balance break-words text-4xl font-bold leading-[1.15] tracking-tight @3xl:text-6xl">{c.headline}</h1>
              {c.about && <p className="mt-5 max-w-xl whitespace-pre-line text-lg leading-relaxed text-white/80">{c.about}</p>}
              <div className="mt-8 flex flex-col gap-3 @md:flex-row">
                {whatsapp}
                {c.phone && (
                  <button type="button" onClick={inactive} className="inline-flex min-h-13 items-center justify-center gap-2.5 rounded-2xl border border-white/25 px-6 py-3.5 text-base font-medium transition hover:bg-white/10">
                    <Phone className="h-5 w-5" /> <span dir="ltr">{c.phone}</span>
                  </button>
                )}
              </div>
              <button type="button" onClick={() => request.current?.scrollIntoView()}
                className="mt-4 inline-flex min-h-11 items-center gap-2 text-start font-medium text-white underline decoration-white/40 underline-offset-4 hover:decoration-white">
                <ClipboardList className="h-5 w-5 shrink-0" style={{ color: accent }} /> {requestTitle(c.language)}
              </button>
            </div>
            <div aria-hidden className="relative mx-auto hidden h-80 w-80 items-center justify-center @4xl:flex">
              <div className="absolute inset-0 rounded-full border border-white/10" />
              <div className="absolute inset-8 rounded-full border border-white/15" />
              <div className="absolute inset-16 rounded-full opacity-40" style={{ background: accent, filter: "blur(30px)" }} />
              <span className="relative flex h-40 w-40 rotate-6 items-center justify-center rounded-[2.5rem] shadow-2xl" style={{ background: accent, color: ink }}><Icon className="h-20 w-20" /></span>
            </div>
          </div>
        </div>
      </header>

      {c.services.length > 0 && (
        <section className="mx-auto max-w-6xl px-5 py-16 @3xl:px-10 @3xl:py-24">
          <h2 className={heading}>{t.services}</h2>
          <div className="mt-8 grid gap-3 @lg:grid-cols-2 @lg:gap-4 @4xl:grid-cols-3">
            {c.services.map((s, i) => (
              <div key={i} className="flex gap-4 rounded-3xl border border-slate-200 p-5 transition hover:-translate-y-1 hover:shadow-lg @lg:p-6">
                <CheckCircle2 className="mt-0.5 h-6 w-6 shrink-0" style={{ color: ink, fill: accent }} />
                <div className="min-w-0">
                  <h3 className="break-words text-lg font-semibold text-slate-900">{s.title}</h3>
                  {s.text && <p className="mt-1 leading-relaxed text-slate-600">{s.text}</p>}
                </div>
              </div>
            ))}
          </div>
        </section>
      )}

      {c.posts.length > 0 && (
        <section className="py-16 @3xl:py-24" style={{ background: `color-mix(in srgb, ${soft} 45%, #fff)` }}>
          <div className="mx-auto max-w-6xl">
            <div className="px-5 @3xl:px-10">
              <h2 className={heading}>{t.feed}</h2>
              <p className="mt-2 text-slate-600">{t.feedNote}</p>
            </div>
            <div tabIndex={0} role="group" aria-label={t.feed}
              className="mt-8 flex snap-x snap-mandatory gap-4 overflow-x-auto scroll-px-5 px-5 pb-4 @2xl:grid @2xl:grid-cols-2 @2xl:gap-6 @2xl:overflow-visible @3xl:px-10 @5xl:grid-cols-3">
              {c.posts.map((p, i) => (
                <article key={i} className="w-[84%] shrink-0 snap-start overflow-hidden rounded-3xl bg-white shadow-sm ring-1 ring-slate-200 @2xl:w-auto">
                  <div className="flex items-center gap-3 p-4">
                    <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full" style={{ background: ink, color: accent }}><Icon className="h-5 w-5" /></span>
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-sm font-semibold text-slate-900">{c.businessName}</p>
                      {c.area && <p className="truncate text-xs text-slate-500">{c.area}</p>}
                    </div>
                    {p.label && <span className="max-w-[45%] truncate rounded-full px-3 py-1 text-xs font-medium" style={{ background: soft, color: ink }}>{p.label}</span>}
                  </div>
                  <div className="aspect-[4/3] overflow-hidden"><PostArt art={p.art} icon={Icon} before={t.before} after={t.after} /></div>
                  <div className="p-4">
                    <div aria-hidden className="flex gap-4 text-slate-700"><Heart className="h-6 w-6" /><MessageCircle className="h-6 w-6" /><Send className="h-6 w-6" /><Bookmark className="ms-auto h-6 w-6" /></div>
                    <p className="mt-3 whitespace-pre-line break-words leading-relaxed text-slate-700">{p.text}</p>
                  </div>
                </article>
              ))}
            </div>
          </div>
        </section>
      )}

      {c.steps.length > 0 && (
        <section className="mx-auto max-w-6xl px-5 py-16 @3xl:px-10 @3xl:py-24">
          <h2 className={heading}>{t.steps}</h2>
          <ol className="mt-8 grid gap-4 @3xl:auto-cols-fr @3xl:grid-flow-col">
            {c.steps.map((s, i) => (
              <li key={i} className="flex items-center gap-4 rounded-3xl p-5 @3xl:flex-col @3xl:items-start @3xl:p-7" style={{ background: soft }}>
                <span className="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl text-xl font-bold" style={{ background: ink, color: accent }}>{i + 1}</span>
                <span className="min-w-0 break-words text-lg font-medium text-slate-900">{s}</span>
              </li>
            ))}
          </ol>
        </section>
      )}

      <section ref={request} style={{ background: `color-mix(in srgb, ${soft} 45%, #fff)` }}>
        <div className="mx-auto max-w-6xl px-5 py-16 @3xl:px-10 @3xl:py-24"><RequestForm content={c} /></div>
      </section>

      <footer className="px-5 py-16 text-center text-white" style={{ background: ink }}>
        <h2 className="text-balance text-3xl font-bold @3xl:text-4xl">{t.ready}</h2>
        <div className="mt-7 hidden @md:block">{whatsapp}</div>
        <p className="mt-8 text-sm text-white/70">{t.footer}</p>
      </footer>

      {/* On a phone the way to write is always at hand */}
      <div className="sticky bottom-0 z-10 grid border-t border-slate-200 bg-white/95 p-3 backdrop-blur @md:hidden">{whatsapp}</div>

      <div role="status" className="pointer-events-none sticky bottom-24 z-20 flex h-0 items-end justify-center px-5">
        {notice > 0 && <p className="max-w-sm rounded-2xl bg-slate-900 px-5 py-3.5 text-center text-sm text-white shadow-2xl ring-1 ring-white/15">{t.inactive}</p>}
      </div>
    </div>
  );
}
