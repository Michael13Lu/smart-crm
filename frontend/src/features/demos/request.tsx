"use client";

import { useEffect, useState } from "react";
import { MessageCircle } from "lucide-react";
import type { DemoContent, DemoLanguage } from "./types";

type Key = "badge" | "title" | "name" | "phone" | "phoneHint" | "service" | "notSure" | "details" | "detailsHint" | "submit" | "message" | "ready"
  | "open" | "edit" | "note" | "write" | "ask" | "services" | "feed" | "steps" | "before" | "after" | "call" | "footer";

const TEXTS: Record<DemoLanguage, Record<Key, string>> = {
  he: {
    badge: "דף לדוגמה, העסק אינו אמיתי", title: "כתבו מה צריך, ונחזור אליכם", name: "שם", phone: "טלפון", phoneHint: "מספר טלפון, 9 ספרות לפחות",
    service: "במה מדובר", notSure: "אחר / לא בטוחים", details: "מה צריך?", detailsHint: "מה קרה, איפה ומתי נוח לדבר", submit: "הכנת הפנייה לוואטסאפ",
    message: "פנייה חדשה מהאתר", ready: "זו ההודעה שבעל העסק יקבל בוואטסאפ", open: "פתיחה בוואטסאפ שלי", edit: "תיקון הפרטים",
    note: "זו דוגמה: הפרטים לא נשמרים ולא נשלחים לאף אחד. אפשר לשלוח את ההודעה לעצמכם ולראות איך היא נראית. בדף האמיתי ייפתח צ'אט עם העסק.",
    write: "כתבו לנו בוואטסאפ", ask: "לשאול על זה",
    services: "במה אפשר לעזור", feed: "מהעמוד שלנו", steps: "איך זה עובד", before: "לפני", after: "אחרי",
    call: "זו רק דוגמה. בדף האמיתי הכפתור יתקשר לעסק.", footer: "זהו דף לדוגמה. כך יכול להיראות הדף של העסק שלכם.",
  },
  ru: {
    badge: "Страница-пример, бизнес вымышленный", title: "Напишите, что нужно, и мы перезвоним", name: "Имя", phone: "Телефон", phoneHint: "Номер телефона, не меньше 9 цифр",
    service: "О чём речь", notSure: "Другое / не знаю", details: "Что нужно?", detailsHint: "Что случилось, где и когда удобно поговорить", submit: "Подготовить заявку для WhatsApp",
    message: "Новая заявка с сайта", ready: "Такое сообщение владелец получит в WhatsApp", open: "Открыть в моём WhatsApp", edit: "Исправить",
    note: "Это пример: данные не сохраняются и никому не отправляются. Можно отправить сообщение себе и посмотреть, как оно выглядит. На настоящей странице откроется чат с бизнесом.",
    write: "Написать в WhatsApp", ask: "Спросить об этом",
    services: "Чем можем помочь", feed: "Наша лента", steps: "Как это работает", before: "До", after: "После",
    call: "Это только пример. На настоящей странице кнопка позвонит в бизнес.", footer: "Это страница-пример. Так может выглядеть страница вашего бизнеса.",
  },
  en: {
    badge: "Example page, not a real business", title: "Write what you need and we will call back", name: "Name", phone: "Phone", phoneHint: "A phone number, at least 9 digits",
    service: "What it is about", notSure: "Other / not sure", details: "What do you need?", detailsHint: "What happened, where, and when to call", submit: "Prepare the WhatsApp request",
    message: "New request from the site", ready: "This is the message the owner gets on WhatsApp", open: "Open in my WhatsApp", edit: "Edit",
    note: "This is an example: your details are not saved or sent to anyone. You can send the message to yourself to see how it looks. On the real page a chat with the business opens.",
    write: "Message on WhatsApp", ask: "Ask about this",
    services: "How we can help", feed: "From our page", steps: "How it works", before: "Before", after: "After",
    call: "This is only an example. On the real page this button calls the business.", footer: "This is an example page. Your business's page could look like this.",
  },
};

export const PHONE_PATTERN = "\\+?([\\s\\(\\)\\-]*[0-9]){9,15}\\s*";

/**
 * The request a visitor writes, shared by the whole page: a service lower down can fill it, and every WhatsApp button leads to it.
 * The business is invented, so nothing is stored and the link has no number: WhatsApp asks whom to send it to.
 */
export function useRequest(c: DemoContent) {
  const t = TEXTS[c.language];
  const [r, setR] = useState({ name: "", phone: "", service: "", details: "" });
  const [ready, setReady] = useState(false);
  const [away, setAway] = useState(false);
  const [box, setBox] = useState<HTMLDivElement | null>(null);
  const services = c.services.filter((s) => s.title);

  // The bar at the bottom of a phone appears once the form is out of sight
  useEffect(() => {
    if (!box) return;
    const watch = new IntersectionObserver(([e]) => setAway(!e.isIntersecting));
    watch.observe(box);
    return () => watch.disconnect();
  }, [box]);

  const set = (part: Partial<typeof r>) => setR((x) => ({ ...x, ...part }));
  const lines = [
    `${t.name}: ${r.name.trim()}`,
    `${t.phone}: ${r.phone.trim()}`,
    services.length > 0 && `${t.service}: ${r.service || t.notSure}`,
    r.details.trim() && `${t.details} ${r.details.trim()}`,
  ].filter(Boolean).join("\n");
  return {
    t, r, set, ready, away, box: setBox, services, lines,
    link: `https://wa.me/?text=${encodeURIComponent(`*${t.message}*\n${lines}`)}`,
    submit: (e: React.FormEvent) => { e.preventDefault(); setReady(true); },
    edit: () => setReady(false),
    /** Leads to the form, with a service already chosen when it came from one. */
    open: (service?: string) => {
      if (service) { set({ service }); setReady(false); }
      box?.scrollIntoView({ block: "center" });
    },
  };
}
export type RequestState = Omit<ReturnType<typeof useRequest>, "box">;

/** The finished message as the owner will see it, and the way to send it. */
export function ReadyMessage({ q, button }: { q: RequestState; button: string }) {
  return (
    <div role="status">
      <p className="font-semibold">{q.t.ready}</p>
      <p className="mt-3 w-fit max-w-full whitespace-pre-line break-words rounded-xl rounded-ss-none bg-[#d9fdd3] px-4 py-3 leading-relaxed text-slate-900 shadow-sm">
        <b>{q.t.message}</b>{"\n"}{q.lines}
      </p>
      <div className="mt-4 flex flex-wrap items-center gap-x-5 gap-y-3">
        <a href={q.link} target="_blank" rel="noopener noreferrer" className={button}><MessageCircle className="h-5 w-5" /> {q.t.open}</a>
        <button type="button" onClick={q.edit} className="min-h-11 underline underline-offset-4">{q.t.edit}</button>
      </div>
      <p className="mt-3 text-sm leading-relaxed opacity-75">{q.t.note}</p>
    </div>
  );
}

/** Says, for a few seconds, that the phone is not a real one. */
export function useCallNotice(text: string) {
  const [shown, setShown] = useState(0);
  useEffect(() => {
    if (!shown) return;
    const timer = setTimeout(() => setShown(0), 4500);
    return () => clearTimeout(timer);
  }, [shown]);
  return {
    call: () => setShown((n) => n + 1),
    notice: (
      <div role="status" className="pointer-events-none sticky bottom-24 z-30 flex h-0 items-end justify-center px-5">
        {shown > 0 && <p className="max-w-sm rounded-xl bg-slate-900 px-5 py-3.5 text-center text-sm text-white shadow-2xl ring-1 ring-white/15">{text}</p>}
      </div>
    ),
  };
}

/** On a phone, once the form is out of sight, the way to write stays at hand. */
export function WriteBar({ q, button }: { q: RequestState; button: string }) {
  if (!q.away) return null;
  return (
    <div className="sticky bottom-0 z-20 grid border-t border-black/10 bg-white p-3 @4xl:hidden">
      <button type="button" onClick={() => q.open()} className={button}><MessageCircle className="h-5 w-5" /> {q.t.write}</button>
    </div>
  );
}
