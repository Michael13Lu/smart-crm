using System.Text;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>What the site check (or its absence) says about a business, in the order worth mentioning.</summary>
public enum ProspectFinding { NoWebsite, Unreachable, NoBooking, NotMobile, NoContactForm, NoHttps, NoWhatsApp, Outdated }

/// <summary>
/// Drafts of personal messages to a local business: one concrete observation from its site,
/// one offer for its niche and a small first step. Hebrew, Russian or English. The user edits and sends them.
/// </summary>
public static class ProspectMessages
{
    public static readonly string[] Languages = ["he", "ru", "en"];

    /// <summary>Findings from the stored site check. Booking only matters where clients book appointments.</summary>
    public static List<ProspectFinding> Findings(Prospect p, DateTime nowUtc)
    {
        var list = new List<ProspectFinding>();
        if (string.IsNullOrWhiteSpace(p.Website)) { list.Add(ProspectFinding.NoWebsite); return list; }
        if (p.AuditedAt is null) return list;
        if (p.SiteReachable == false) { list.Add(ProspectFinding.Unreachable); return list; }
        if (p.HasBooking == false && p.Niche is ProspectNiche.Clinic or ProspectNiche.Beauty or ProspectNiche.Auto) list.Add(ProspectFinding.NoBooking);
        if (p.MobileFriendly == false) list.Add(ProspectFinding.NotMobile);
        if (p.HasContactForm == false) list.Add(ProspectFinding.NoContactForm);
        if (p.Https == false) list.Add(ProspectFinding.NoHttps);
        if (p.HasWhatsApp == false) list.Add(ProspectFinding.NoWhatsApp);
        if (p.CopyrightYear is { } y && y <= nowUtc.Year - 3) list.Add(ProspectFinding.Outdated);
        return list;
    }

    /// <summary>kind: "first" (the opening message) or "followup" (a short reminder a few days later).</summary>
    public static string Build(Prospect p, string language, string kind, string sender, DateTime nowUtc)
    {
        var lang = Languages.Contains(language) ? language : "he";
        var t = Texts[lang];
        var sb = new StringBuilder();
        sb.Append(string.IsNullOrWhiteSpace(p.ContactPerson) ? t.Hello : string.Format(t.HelloName, p.ContactPerson.Trim())).Append('\n');

        if (kind == "followup")
        {
            sb.Append(string.Format(t.FollowUp, p.Name)).Append("\n\n").Append(sender);
            return sb.ToString();
        }

        sb.Append(string.IsNullOrWhiteSpace(p.City) ? string.Format(t.Intro, sender) : string.Format(t.IntroCity, sender, p.City.Trim()));
        sb.Append("\n\n");
        // At most two observations: enough to show the site was really looked at, short enough to be read.
        foreach (var f in Findings(p, nowUtc).Take(2))
            sb.Append(string.Format(t.Observations[f], p.Name, Host(p.Website), p.CopyrightYear)).Append('\n');
        sb.Append(t.Offers[p.Niche]).Append("\n\n");
        sb.Append(string.Format(t.Ask, p.Name)).Append("\n\n");
        sb.Append(t.Thanks).Append('\n').Append(sender);
        return sb.ToString();
    }

    private static string Host(string? website) =>
        SiteAuditor.TryNormalize(website, out var u) ? u.Host.Replace("www.", "") : website ?? "";

    private sealed record Lang(
        string Hello, string HelloName, string Intro, string IntroCity,
        Dictionary<ProspectFinding, string> Observations, Dictionary<ProspectNiche, string> Offers,
        string Ask, string Thanks, string FollowUp);

    // {0} business name, {1} site host, {2} copyright year
    private static readonly Dictionary<string, Lang> Texts = new()
    {
        ["he"] = new(
            Hello: "שלום,",
            HelloName: "שלום {0},",
            Intro: "שמי {0}, אני מפתח תוכנה ועובד עם עסקים קטנים.",
            IntroCity: "שמי {0}, אני מפתח תוכנה ועובד עם עסקים קטנים ב{1}.",
            Observations: new()
            {
                [ProspectFinding.NoWebsite] = "לא מצאתי אתר של {0}, ולקוחות שמחפשים בגוגל לא מוצאים מידע ודרך נוחה לפנות.",
                [ProspectFinding.Unreachable] = "ניסיתי להיכנס לאתר שלכם ({1}) והוא לא נפתח כרגע.",
                [ProspectFinding.NoBooking] = "שמתי לב שבאתר שלכם אין אפשרות לקבוע תור אונליין, ולקוחות צריכים להתקשר.",
                [ProspectFinding.NotMobile] = "האתר שלכם לא מותאם לטלפון נייד, ורוב הלקוחות גולשים היום מהנייד.",
                [ProspectFinding.NoContactForm] = "באתר אין טופס פנייה, ולקוח שמגיע בערב או בסוף השבוע לא יכול להשאיר פרטים.",
                [ProspectFinding.NoHttps] = "האתר שלכם עדיין לא מאובטח (בלי https), והדפדפן מציג לגולשים אזהרה.",
                [ProspectFinding.NoWhatsApp] = "אין באתר כפתור וואטסאפ, שהוא היום הדרך הכי נוחה ללקוחות לפנות.",
                [ProspectFinding.Outdated] = "נראה שהאתר לא עודכן מאז {2}.",
            },
            Offers: new()
            {
                [ProspectNiche.Clinic] = "אני בונה מערכות פשוטות לקביעת תורים עם תזכורות אוטומטיות בוואטסאפ וב-SMS, שמפחיתות ביטולים ושיחות טלפון.",
                [ProspectNiche.Beauty] = "אני בונה מערכות פשוטות להזמנת תורים אונליין, עם תזכורות בוואטסאפ וניהול לקוחות ומנויים.",
                [ProspectNiche.Professional] = "אני עוזר למשרדים לחסוך זמן: ניהול לקוחות ומסמכים, אוטומציה של אקסל ודוחות, וטופס קליטה אונליין ללקוחות חדשים.",
                [ProspectNiche.Auto] = "אני בונה מערכות פשוטות לניהול הזמנות עבודה ומעקב אחרי תיקונים, עם הודעה אוטומטית ללקוח כשהרכב מוכן.",
                [ProspectNiche.Other] = "אני בונה אתרים, מערכות לניהול לקוחות ואוטומציות קטנות שחוסכות זמן לעסק.",
            },
            Ask: "אשמח לשיחה קצרה של 15 דקות, ללא עלות וללא התחייבות, כדי לבדוק אם זה יכול לעזור ל{0}.",
            Thanks: "תודה,",
            FollowUp: "רציתי לוודא שההודעה הקודמת שלי הגיעה. אם זה רלוונטי ל{0}, אשמח לשיחה קצרה בזמן שנוח לכם. ואם לא, פשוט תכתבו לי ולא אטריד יותר."),

        ["ru"] = new(
            Hello: "Здравствуйте!",
            HelloName: "Здравствуйте, {0}!",
            Intro: "Меня зовут {0}, я разработчик и работаю с небольшими бизнесами.",
            IntroCity: "Меня зовут {0}, я разработчик и работаю с небольшими бизнесами в городе {1}.",
            Observations: new()
            {
                [ProspectFinding.NoWebsite] = "Я не нашёл сайта «{0}», и клиенты, которые ищут вас в Google, не видят ни информации, ни удобного способа связаться.",
                [ProspectFinding.Unreachable] = "Я попробовал открыть ваш сайт ({1}), и сейчас он не открывается.",
                [ProspectFinding.NoBooking] = "Заметил, что на вашем сайте нельзя записаться онлайн — клиентам приходится звонить.",
                [ProspectFinding.NotMobile] = "Ваш сайт не адаптирован под телефон, а большинство клиентов сегодня заходит с мобильного.",
                [ProspectFinding.NoContactForm] = "На сайте нет формы заявки, и клиент, который зашёл вечером или в выходной, не может оставить контакты.",
                [ProspectFinding.NoHttps] = "Ваш сайт пока без https, и браузер показывает посетителям предупреждение о небезопасном соединении.",
                [ProspectFinding.NoWhatsApp] = "На сайте нет кнопки WhatsApp, хотя сегодня клиентам так удобнее всего написать.",
                [ProspectFinding.Outdated] = "Похоже, сайт не обновлялся с {2} года.",
            },
            Offers: new()
            {
                [ProspectNiche.Clinic] = "Я делаю простые системы онлайн-записи с автоматическими напоминаниями в WhatsApp и SMS — меньше отмен и звонков.",
                [ProspectNiche.Beauty] = "Я делаю простую онлайн-запись с напоминаниями в WhatsApp, учётом клиентов и абонементов.",
                [ProspectNiche.Professional] = "Я помогаю офисам экономить время: учёт клиентов и документов, автоматизация Excel и отчётов, онлайн-анкета для новых клиентов.",
                [ProspectNiche.Auto] = "Я делаю простые системы учёта заказ-нарядов и статусов ремонта с автоматическим сообщением клиенту, когда машина готова.",
                [ProspectNiche.Other] = "Я делаю сайты, системы учёта клиентов и небольшие автоматизации, которые экономят бизнесу время.",
            },
            Ask: "Буду рад короткому бесплатному созвону на 15 минут, без обязательств, — посмотрим, может ли это пригодиться «{0}».",
            Thanks: "Спасибо,",
            FollowUp: "Хотел убедиться, что моё прошлое сообщение дошло. Если это актуально для «{0}», буду рад коротко созвониться в удобное время. А если нет — просто напишите, и я больше не побеспокою."),

        ["en"] = new(
            Hello: "Hi,",
            HelloName: "Hi {0},",
            Intro: "My name is {0}. I'm a software developer working with small businesses.",
            IntroCity: "My name is {0}. I'm a software developer working with small businesses in {1}.",
            Observations: new()
            {
                [ProspectFinding.NoWebsite] = "I couldn't find a website for {0}, so people searching on Google don't find information or an easy way to reach you.",
                [ProspectFinding.Unreachable] = "I tried to open your website ({1}) and it doesn't load at the moment.",
                [ProspectFinding.NoBooking] = "I noticed your website has no online booking, so clients have to call.",
                [ProspectFinding.NotMobile] = "Your website isn't adapted for phones, and most clients browse on mobile today.",
                [ProspectFinding.NoContactForm] = "There's no contact form on the site, so someone visiting in the evening or on the weekend can't leave their details.",
                [ProspectFinding.NoHttps] = "Your website isn't secured yet (no https), so browsers show visitors a warning.",
                [ProspectFinding.NoWhatsApp] = "There's no WhatsApp button on the site, which is the easiest way for clients to reach you today.",
                [ProspectFinding.Outdated] = "It looks like the website hasn't been updated since {2}.",
            },
            Offers: new()
            {
                [ProspectNiche.Clinic] = "I build simple appointment booking with automatic WhatsApp and SMS reminders, which cuts no-shows and phone calls.",
                [ProspectNiche.Beauty] = "I build simple online booking with WhatsApp reminders, plus client and membership tracking.",
                [ProspectNiche.Professional] = "I help offices save time: client and document tracking, Excel and report automation, and an online intake form for new clients.",
                [ProspectNiche.Auto] = "I build simple work-order and repair-status tracking, with an automatic message to the client when the car is ready.",
                [ProspectNiche.Other] = "I build websites, client management systems and small automations that save a business time.",
            },
            Ask: "I'd be happy to have a short free 15-minute call, no obligation, to see if this could help {0}.",
            Thanks: "Thanks,",
            FollowUp: "I wanted to make sure my previous message reached you. If this is relevant for {0}, I'd be glad to have a short call at a time that suits you. If not, just let me know and I won't bother you again."),
    };
}
