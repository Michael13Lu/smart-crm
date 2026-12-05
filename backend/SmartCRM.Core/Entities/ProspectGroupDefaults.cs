namespace SmartCRM.Core.Entities;

/// <summary>The groups every database starts with. Fixed ids, so the migration can move old niches into them.</summary>
public static class ProspectGroupDefaults
{
    public static readonly Guid Clinic = new("6f1c2a10-0000-4000-8000-000000000001");
    public static readonly Guid Beauty = new("6f1c2a10-0000-4000-8000-000000000002");
    public static readonly Guid Professional = new("6f1c2a10-0000-4000-8000-000000000003");
    public static readonly Guid Auto = new("6f1c2a10-0000-4000-8000-000000000004");

    private static readonly DateTime Created = new(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);

    public static ProspectGroup[] All =>
    [
        new()
        {
            Id = Clinic, TypicalValue = 80, Name = "Clinics & dentists", NeedsBooking = true, SortOrder = 1, CreatedAt = Created,
            OfferHe = "אני בונה מערכות פשוטות לקביעת תורים עם תזכורות אוטומטיות בוואטסאפ וב-SMS, שמפחיתות ביטולים ושיחות טלפון.",
            OfferRu = "Я делаю простые системы онлайн-записи с автоматическими напоминаниями в WhatsApp и SMS — меньше отмен и звонков.",
            OfferEn = "I build simple appointment booking with automatic WhatsApp and SMS reminders, which cuts no-shows and phone calls.",
        },
        new()
        {
            Id = Beauty, TypicalValue = 50, Name = "Beauty & fitness", NeedsBooking = true, SortOrder = 2, CreatedAt = Created,
            OfferHe = "אני בונה מערכות פשוטות להזמנת תורים אונליין, עם תזכורות בוואטסאפ וניהול לקוחות ומנויים.",
            OfferRu = "Я делаю простую онлайн-запись с напоминаниями в WhatsApp, учётом клиентов и абонементов.",
            OfferEn = "I build simple online booking with WhatsApp reminders, plus client and membership tracking.",
        },
        new()
        {
            Id = Professional, TypicalValue = 70, Name = "Accountants & lawyers", NeedsBooking = false, SortOrder = 3, CreatedAt = Created,
            OfferHe = "אני עוזר למשרדים לחסוך זמן: ניהול לקוחות ומסמכים, אוטומציה של אקסל ודוחות, וטופס קליטה אונליין ללקוחות חדשים.",
            OfferRu = "Я помогаю офисам экономить время: учёт клиентов и документов, автоматизация Excel и отчётов, онлайн-анкета для новых клиентов.",
            OfferEn = "I help offices save time: client and document tracking, Excel and report automation, and an online intake form for new clients.",
        },
        new()
        {
            Id = Auto, TypicalValue = 60, Name = "Garages & workshops", NeedsBooking = true, SortOrder = 4, CreatedAt = Created,
            OfferHe = "אני בונה מערכות פשוטות לניהול הזמנות עבודה ומעקב אחרי תיקונים, עם הודעה אוטומטית ללקוח כשהרכב מוכן.",
            OfferRu = "Я делаю простые системы учёта заказ-нарядов и статусов ремонта с автоматическим сообщением клиенту, когда машина готова.",
            OfferEn = "I build simple work-order and repair-status tracking, with an automatic message to the client when the car is ready.",
        },
    ];
}
