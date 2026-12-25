"use client";

import { useState } from "react";
import { ClipboardList, MessageCircle, Pencil } from "lucide-react";
import type { DemoContent, DemoLanguage } from "./types";

type Key = "title" | "intro" | "name" | "phone" | "phoneHint" | "service" | "notSure" | "details" | "detailsHint" | "submit"
  | "message" | "ready" | "open" | "edit" | "note";

const TEXTS: Record<DemoLanguage, Record<Key, string>> = {
  he: {
    title: "לא ענינו? השאירו פרטים", intro: "כתבו מה צריך, והפנייה תגיע אלינו לוואטסאפ. נחזור אליכם.", name: "שם", phone: "טלפון",
    phoneHint: "מספר טלפון, 9 ספרות לפחות", service: "במה מדובר", notSure: "אחר / לא בטוחים", details: "פרטים", detailsHint: "מה קרה, איפה ומתי נוח לדבר",
    submit: "הכנת הפנייה לוואטסאפ", message: "פנייה חדשה מהאתר", ready: "זו ההודעה שבעל העסק יקבל בוואטסאפ", open: "פתיחה בוואטסאפ שלי", edit: "תיקון הפרטים",
    note: "זו דוגמה: הפרטים לא נשמרים ולא נשלחים לאף אחד. אפשר לשלוח את ההודעה לעצמכם ולראות איך היא נראית. בדף האמיתי ייפתח צ'אט עם העסק, ונשאר רק ללחוץ על שליחה.",
  },
  ru: {
    title: "Не дозвонились? Оставьте заявку", intro: "Напишите, что нужно, и заявка придёт нам в WhatsApp. Мы перезвоним.", name: "Имя", phone: "Телефон",
    phoneHint: "Номер телефона, не меньше 9 цифр", service: "Что нужно", notSure: "Другое / не знаю", details: "Подробности", detailsHint: "Что случилось, где и когда удобно поговорить",
    submit: "Подготовить заявку для WhatsApp", message: "Новая заявка с сайта", ready: "Такое сообщение владелец получит в WhatsApp", open: "Открыть в моём WhatsApp", edit: "Исправить",
    note: "Это пример: данные не сохраняются и никому не отправляются. Можно отправить сообщение себе и посмотреть, как оно выглядит. На настоящей странице откроется чат с бизнесом, останется нажать «Отправить».",
  },
  en: {
    title: "No answer? Leave a request", intro: "Write what you need and the request reaches us on WhatsApp. We will call you back.", name: "Name", phone: "Phone",
    phoneHint: "A phone number, at least 9 digits", service: "What it is about", notSure: "Other / not sure", details: "Details", detailsHint: "What happened, where, and when to call",
    submit: "Prepare the WhatsApp request", message: "New request from the site", ready: "This is the message the owner gets on WhatsApp", open: "Open in my WhatsApp", edit: "Edit",
    note: "This is an example: your details are not saved or sent to anyone. You can send the message to yourself to see how it looks. On the real page a chat with the business opens, and you only press Send.",
  },
};

export const requestTitle = (language: DemoLanguage) => TEXTS[language].title;

/**
 * "Leave a request": the visitor's details become a ready WhatsApp message.
 * The business is invented, so nothing is stored and the link has no number: WhatsApp asks whom to send it to.
 */
export function RequestForm({ content: c }: { content: DemoContent }) {
  const [r, setR] = useState({ name: "", phone: "", service: "", details: "" });
  const [ready, setReady] = useState(false);
  const t = TEXTS[c.language];
  const services = c.services.filter((s) => s.title);
  const set = (part: Partial<typeof r>) => setR((x) => ({ ...x, ...part }));

  const message = [
    `*${t.message}*`,
    `${t.name}: ${r.name.trim()}`,
    `${t.phone}: ${r.phone.trim()}`,
    services.length > 0 && `${t.service}: ${r.service || t.notSure}`,
    r.details.trim() && `${t.details}: ${r.details.trim()}`,
  ].filter(Boolean).join("\n");

  const input = "mt-1.5 w-full rounded-2xl border border-slate-300 bg-white px-4 py-3 text-base text-slate-900 placeholder:text-slate-500 focus:outline-none focus:ring-2 focus:ring-slate-900";
  const label = "block text-sm font-medium text-slate-700";
  const green = "inline-flex min-h-13 items-center justify-center gap-2.5 rounded-2xl bg-[#25d366] px-6 py-3.5 text-base font-semibold text-[#06281a] transition hover:brightness-95";

  return (
    <div className="grid items-start gap-8 @4xl:grid-cols-[1fr_1.25fr] @4xl:gap-14">
      <div>
        <span className="flex h-14 w-14 items-center justify-center rounded-2xl" style={{ background: "var(--a)", color: "var(--ink)" }}><ClipboardList className="h-7 w-7" /></span>
        <h2 className="mt-5 text-balance text-3xl font-bold tracking-tight text-slate-900 @3xl:text-4xl">{t.title}</h2>
        <p className="mt-3 text-lg leading-relaxed text-slate-600">{t.intro}</p>
      </div>

      <div className="min-w-0 rounded-3xl border border-slate-200 bg-white p-5 shadow-sm @lg:p-7">
        {ready ? (
          <div role="status">
            <p className="font-semibold text-slate-900">{t.ready}</p>
            <div className="mt-4 rounded-2xl bg-[#efeae2] p-4">
              <p className="w-fit max-w-full whitespace-pre-line break-words rounded-2xl rounded-ss-none bg-white px-4 py-3 leading-relaxed text-slate-800 shadow-sm">
                <b>{t.message}</b>{message.slice(t.message.length + 2)}
              </p>
            </div>
            <div className="mt-5 flex flex-col gap-3 @lg:flex-row">
              <a href={`https://wa.me/?text=${encodeURIComponent(message)}`} target="_blank" rel="noopener noreferrer" className={green}><MessageCircle className="h-5 w-5" /> {t.open}</a>
              <button type="button" onClick={() => setReady(false)} className="inline-flex min-h-13 items-center justify-center gap-2 rounded-2xl border border-slate-300 px-6 py-3.5 font-medium text-slate-700 transition hover:bg-slate-50"><Pencil className="h-4 w-4" /> {t.edit}</button>
            </div>
            <p className="mt-4 text-sm leading-relaxed text-slate-600">{t.note}</p>
          </div>
        ) : (
          <form onSubmit={(e) => { e.preventDefault(); setReady(true); }} className="grid gap-4 @lg:grid-cols-2">
            <label className={label}>{t.name}
              <input required pattern=".*\S.*" maxLength={60} autoComplete="name" value={r.name} onChange={(e) => set({ name: e.target.value })} className={input} />
            </label>
            <label className={label}>{t.phone}
              <input required type="tel" dir="ltr" pattern="\+?([\s\(\)\-]*[0-9]){9,15}\s*" title={t.phoneHint} maxLength={25} autoComplete="tel" value={r.phone}
                onChange={(e) => set({ phone: e.target.value })} className={`${input} ${c.language === "he" ? "text-right" : ""}`} />
            </label>
            {services.length > 0 && (
              <label className={`${label} @lg:col-span-2`}>{t.service}
                <select value={r.service} onChange={(e) => set({ service: e.target.value })} className={input}>
                  <option value="">{t.notSure}</option>
                  {services.map((s, i) => <option key={i} value={s.title}>{s.title}</option>)}
                </select>
              </label>
            )}
            <label className={`${label} @lg:col-span-2`}>{t.details}
              <textarea rows={3} maxLength={500} placeholder={t.detailsHint} value={r.details} onChange={(e) => set({ details: e.target.value })} className={input} />
            </label>
            <button type="submit" className={`${green} @lg:col-span-2`}><MessageCircle className="h-5 w-5" /> {t.submit}</button>
          </form>
        )}
      </div>
    </div>
  );
}
