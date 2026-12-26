using System.Globalization;
using System.Text;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>A preparation draft for a meeting. The user edits it; nothing here is sent to the business.</summary>
public record MeetingPrepDraft(string Goal, string Facts, string Assumptions, string Intro, string Questions, string Offers);

/// <summary>
/// Builds the meeting preparation from what is already known: the card, the site check, the score and the log.
/// Facts (sure) are kept apart from assumptions (to check at the meeting). The introduction and the questions are in the
/// business's language, because they are said to the business; the rest is the user's own notes, in English like the app.
/// </summary>
public static class MeetingPrep
{
    public static MeetingPrepDraft Build(
        Prospect p, IReadOnlyList<ProspectContact> log, IReadOnlyList<ServiceOffer> catalogue,
        string language, string sender, DateTime nowUtc)
    {
        var lang = ProspectMessages.Languages.Contains(language) ? language : "he";
        var findings = ProspectMessages.Findings(p, nowUtc);
        var offers = Matching(catalogue, findings);
        return new MeetingPrepDraft(
            Goal(p, offers),
            Facts(p, log),
            Assumptions(p, findings),
            ProspectMessages.Introduction(p, lang, sender, nowUtc),
            Questions(lang, findings),
            OfferLines(offers, findings));
    }

    /// <summary>Active catalogue items that answer at least one finding, in catalogue order.</summary>
    public static List<ServiceOffer> Matching(IReadOnlyList<ServiceOffer> catalogue, IReadOnlyCollection<ProspectFinding> findings) =>
        catalogue.Where(o => o.IsActive && Solves(o).Any(findings.Contains)).OrderBy(o => o.SortOrder).ToList();

    public static IEnumerable<ProspectFinding> Solves(ServiceOffer o) =>
        o.Solves.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Enum.TryParse<ProspectFinding>(s, out var f) ? f : (ProspectFinding?)null)
            .Where(f => f is not null).Select(f => f!.Value);

    /// <summary>What the client is told: the price for the first clients while it is set, else the usual one. A draft price is not told.</summary>
    public static string Price(ServiceOffer o) =>
        !o.Approved ? "price not set" : o.FirstPrice is { } first ? Range(first, first, o.Currency) : Range(o.PriceFrom, o.PriceTo, o.Currency);

    /// <summary>The same for the user's own preparation, with the usual price and the monthly payment beside it.</summary>
    private static string OwnPrice(ServiceOffer o)
    {
        if (!o.Approved) return Price(o);
        var usual = o.FirstPrice is null ? "" : o.PriceFrom is null && o.PriceTo is null ? " (first clients)" : $" (first clients, usually {Range(o.PriceFrom, o.PriceTo, o.Currency)})";
        var monthly = o.MonthlyFrom is null && o.MonthlyTo is null ? "" : $" + {Range(o.MonthlyFrom, o.MonthlyTo, o.Currency)} a month";
        return Price(o) + usual + monthly;
    }

    public static string Range(decimal? from, decimal? to, string unit)
    {
        static string N(decimal d) => d.ToString("#,0.##", CultureInfo.InvariantCulture);
        return (from, to) switch
        {
            ({ } a, { } b) when a != b => $"{N(a)}–{N(b)} {unit}",
            ({ } a, _) => $"{N(a)} {unit}",
            (null, { } b) => $"up to {N(b)} {unit}",
            _ => "price not set",
        };
    }

    private static string Goal(Prospect p, List<ServiceOffer> offers) => p.Status switch
    {
        ProspectStatus.Proposal => "Agree on the scope, the price and the start date.",
        _ when offers.Count > 0 =>
            $"Understand how they work with clients today, check whether {offers[0].Name.ToLowerInvariant()} would really help, and agree on a next step.",
        _ => "Understand how they work with clients today, what gets in the way, and agree on a next step.",
    };

    private static string Facts(Prospect p, IReadOnlyList<ProspectContact> log)
    {
        var sb = new StringBuilder();
        sb.Append("• ").Append(p.Name);
        var where = string.Join(", ", new[] { p.Group?.Name, p.Address ?? p.City }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (where.Length > 0) sb.Append(" — ").Append(where);
        sb.Append('\n');
        if (p.Rating is not null || p.ReviewCount is not null)
            sb.Append("• Google: ").Append(p.Rating is { } r ? $"{r.ToString(CultureInfo.InvariantCulture)}★" : "no rating")
              .Append(p.ReviewCount is { } n ? $", {n} reviews" : "").Append('\n');
        if (!string.IsNullOrWhiteSpace(p.ContactPerson)) sb.Append("• Contact person: ").Append(p.ContactPerson).Append('\n');

        if (string.IsNullOrWhiteSpace(p.Website))
            sb.Append(p.WebsiteState == WebsiteState.NotFound
                ? $"• No website (looked{(p.WebsiteSearchNote is { } n2 ? " on " + n2 : "")}{(p.WebsiteSearchedAt is { } at ? ", " + Day(at) : "")})\n"
                : "• Website: nobody has looked yet\n");
        else if (p.AuditedAt is null) sb.Append("• Site ").Append(p.Website).Append(": not checked yet\n");
        else if (p.SiteReachable == false) sb.Append("• Site ").Append(p.Website).Append(": does not open\n");
        else
        {
            sb.Append("• Site ").Append(p.Website).Append(": ");
            sb.Append(string.Join(", ", new (string, bool?)[]
                {
                    ("HTTPS", p.Https), ("mobile", p.MobileFriendly), ("online booking", p.HasBooking),
                    ("contact form", p.HasContactForm), ("WhatsApp", p.HasWhatsApp),
                }
                .Where(x => x.Item2 is not null).Select(x => (x.Item2 == true ? "has " : "no ") + x.Item1)));
            if (p.CopyrightYear is { } y) sb.Append(", © ").Append(y);
            sb.Append('\n');
        }

        if (p.Score is { } s)
        {
            sb.Append("• Score ").Append(s);
            if (p.PointsNeed is { } counted)
                sb.Append($" (need {counted}, value {ProspectScorer.ValueOf(p)}, reach {ProspectScorer.ReachOf(p)})");
            else if (p.ScoreNeed is not null) sb.Append($" (need {p.ScoreNeed}, value {p.ScoreValue}, reach {p.ScoreReach})");
            sb.Append('\n');
        }
        var contacts = log.Where(c => c.Kind != ContactKind.Note && !c.Automatic).ToList();
        if (contacts.Count > 0)
        {
            sb.Append("• Contacted ").Append(contacts.Count).Append(contacts.Count == 1 ? " time" : " times").Append(":\n");
            foreach (var c in contacts.OrderByDescending(c => c.OccurredAt).Take(3))
            {
                sb.Append("   – ").Append(Day(c.OccurredAt)).Append(' ').Append(c.Kind.ToString().ToLowerInvariant());
                if (c.Outcome != ContactOutcome.None) sb.Append(" → ").Append(OutcomeText(c.Outcome));
                if (!string.IsNullOrWhiteSpace(c.Text)) sb.Append(": ").Append(Short(c.Text, 140));
                sb.Append('\n');
            }
        }
        var notes = log.Where(c => c.Kind == ContactKind.Note && !c.Automatic).OrderByDescending(c => c.OccurredAt).Take(2).ToList();
        foreach (var n in notes) sb.Append("• Note ").Append(Day(n.OccurredAt)).Append(": ").Append(Short(n.Text, 160)).Append('\n');
        if (!string.IsNullOrWhiteSpace(p.Notes)) sb.Append("• Card notes: ").Append(Short(p.Notes, 300)).Append('\n');
        return sb.ToString().TrimEnd();
    }

    private static string Assumptions(Prospect p, List<ProspectFinding> findings)
    {
        var lines = new List<string>();
        if (findings.Contains(ProspectFinding.NoWebsite))
            lines.Add(p.SocialUrl is null
                ? "New clients find them only through Google Maps and word of mouth."
                : "New clients find them through Google Maps and the social page; questions come by phone or DM.");
        if (findings.Contains(ProspectFinding.Unreachable)) lines.Add("Nobody noticed the site is down, or whoever built it is gone.");
        if (findings.Contains(ProspectFinding.NoBooking)) lines.Add("Bookings are taken by phone: calls interrupt the work, and some clients don't show up.");
        if (findings.Contains(ProspectFinding.NotMobile)) lines.Add("Visitors on phones leave the site quickly.");
        if (findings.Contains(ProspectFinding.Outdated)) lines.Add("Nobody updates the site; prices or hours on it may be wrong.");
        if (findings.Contains(ProspectFinding.NoWhatsApp)) lines.Add("Clients would rather write on WhatsApp than call.");
        lines.Add("Budget, deadline and who decides: unknown until asked.");
        return string.Join('\n', lines.Select(l => "• " + l));
    }

    private static string Questions(string lang, List<ProspectFinding> findings)
    {
        var q = QuestionTexts[lang];
        var list = new List<string>();
        if (findings.Contains(ProspectFinding.NoBooking)) list.Add(q.Booking);
        if (findings.Contains(ProspectFinding.NoWebsite) || findings.Contains(ProspectFinding.Unreachable)) list.Add(q.NewClients);
        if (findings.Contains(ProspectFinding.NotMobile) || findings.Contains(ProspectFinding.Outdated)) list.Add(q.SiteOwner);
        if (findings.Contains(ProspectFinding.NoWhatsApp)) list.Add(q.WhatsApp);
        list.AddRange(q.General);
        return string.Join('\n', list.Select(l => "• " + l));
    }

    private static string OfferLines(List<ServiceOffer> offers, List<ProspectFinding> findings)
    {
        if (offers.Count == 0) return "• Nothing in the catalogue matches yet: see what they need at the meeting.";
        return string.Join('\n', offers.Select(o =>
        {
            var answers = Solves(o).Where(findings.Contains).Select(FindingText);
            var line = $"• {o.Name} — {OwnPrice(o)}{(o.Days is { } d ? $", ~{d} days" : "")} (answers: {string.Join(", ", answers)})";
            return string.IsNullOrWhiteSpace(o.Description) ? line : line + "\n   " + o.Description;
        }));
    }

    /// <summary>
    /// A written proposal after the meeting, in the chosen language: what was agreed and what I offer. It goes to the client,
    /// so it carries no internal notes: catalogue items named in the meeting's offers become a clean line (name, price if set,
    /// time, description); "price not set", the "answers:" tags and my own next step stay out.
    /// </summary>
    public static string Proposal(Prospect p, ProspectMeeting m, IReadOnlyList<ServiceOffer> catalogue, string language, string sender)
    {
        var lang = ProspectMessages.Languages.Contains(language) ? language : "he";
        var t = ProposalTexts[lang];
        var sb = new StringBuilder();
        sb.Append(string.IsNullOrWhiteSpace(p.ContactPerson) ? t.Hello : string.Format(t.HelloName, p.ContactPerson.Trim())).Append('\n');
        sb.Append(string.Format(t.Thanks, IsraelTime.ToLocal(m.HeldAt ?? m.StartsAt).ToString("d.M.yyyy", CultureInfo.InvariantCulture))).Append("\n\n");
        if (!string.IsNullOrWhiteSpace(m.Agreements)) sb.Append(t.Agreed).Append('\n').Append(m.Agreements.Trim()).Append("\n\n");
        var offers = ClientOffers(m.Offers, catalogue, t.Days);
        if (offers.Length > 0) sb.Append(t.Offer).Append('\n').Append(offers).Append("\n\n");
        sb.Append(t.Reply).Append("\n\n");
        sb.Append(t.Bye).Append('\n').Append(sender);
        return sb.ToString();
    }

    /// <summary>The offers for the client: catalogue items the meeting text names, else that text without the internal tags.</summary>
    private static string ClientOffers(string? meetingOffers, IReadOnlyList<ServiceOffer> catalogue, string daysWord)
    {
        if (string.IsNullOrWhiteSpace(meetingOffers)) return "";
        var named = catalogue.Where(o => meetingOffers.Contains(o.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (named.Count > 0)
            return string.Join('\n', named.Select(o =>
            {
                var parts = new List<string> { o.Name };
                if (Price(o) is var price and not "price not set") parts.Add(price.Replace("up to ", "≤ "));
                if (o.Days is { } d) parts.Add($"~{d} {daysWord}");
                var line = "• " + string.Join(" — ", parts);
                return string.IsNullOrWhiteSpace(o.Description) ? line : line + "\n   " + o.Description.Trim();
            }));
        return string.Join('\n', meetingOffers.Split('\n')
            .Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"\s*\((answers:|first clients)[^)]*\)", "")
                .Replace(" — price not set", "").Replace("price not set", "").TrimEnd())
            .Where(l => l.Length > 0 && !l.StartsWith("• Nothing in the catalogue", StringComparison.Ordinal))).Trim();
    }

    public static string FindingText(ProspectFinding f) => f switch
    {
        ProspectFinding.NoWebsite => "no website",
        ProspectFinding.Unreachable => "site does not open",
        ProspectFinding.NoBooking => "no online booking",
        ProspectFinding.NotMobile => "not mobile-friendly",
        ProspectFinding.NoContactForm => "no contact form",
        ProspectFinding.NoHttps => "no HTTPS",
        ProspectFinding.NoWhatsApp => "no WhatsApp button",
        _ => "not updated for years",
    };

    public static string OutcomeText(ContactOutcome o) => o switch
    {
        ContactOutcome.NoAnswer => "no answer",
        ContactOutcome.Replied => "replied",
        ContactOutcome.Interested => "interested",
        ContactOutcome.NotNow => "not now",
        ContactOutcome.Refused => "refused",
        _ => "",
    };

    private static string Day(DateTime utc) => IsraelTime.ToLocal(utc).ToString("d MMM", CultureInfo.InvariantCulture);

    private static string Short(string s, int max)
    {
        var one = s.Replace('\n', ' ').Trim();
        return one.Length <= max ? one : one[..max] + "…";
    }

    private sealed record QuestionSet(string Booking, string NewClients, string SiteOwner, string WhatsApp, string[] General);

    private static readonly Dictionary<string, QuestionSet> QuestionTexts = new()
    {
        ["he"] = new(
            Booking: "כמה תורים יש לכם בשבוע, וכמה לקוחות לא מגיעים?",
            NewClients: "מאיפה מגיעים אליכם לקוחות חדשים היום?",
            SiteOwner: "מי מטפל באתר היום, והאם אתם יכולים לעדכן אותו בעצמכם?",
            WhatsApp: "לקוחות כותבים לכם בוואטסאפ? מי עונה להם?",
            General:
            [
                "איך לקוחות קובעים תור או פונים אליכם היום?",
                "מה לוקח לכם הכי הרבה זמן בטלפון ובעבודה המשרדית?",
                "באילו מערכות או אפליקציות אתם משתמשים היום (יומן, אקסל, אפליקציית תורים)?",
                "היה לכם בעבר אתר או מערכת? מה לא עבד?",
                "מה הייתם רוצים לשפר קודם כול?",
                "על איזה תקציב אתם חושבים?",
                "עד מתי הייתם רוצים שזה יעבוד?",
                "מי עוד שותף להחלטה?",
            ]),
        ["ru"] = new(
            Booking: "Сколько у вас записей в неделю и сколько клиентов не приходят?",
            NewClients: "Откуда к вам сейчас приходят новые клиенты?",
            SiteOwner: "Кто сейчас занимается сайтом, и можете ли вы обновлять его сами?",
            WhatsApp: "Пишут ли вам клиенты в WhatsApp? Кто им отвечает?",
            General:
            [
                "Как клиенты сейчас записываются или связываются с вами?",
                "Что отнимает больше всего времени на телефоне и в бумажной работе?",
                "Какими системами или приложениями вы пользуетесь (календарь, Excel, приложение для записи)?",
                "Был ли у вас раньше сайт или система? Что не сработало?",
                "Что хотелось бы улучшить в первую очередь?",
                "На какой бюджет вы ориентируетесь?",
                "К какому сроку хотелось бы, чтобы это заработало?",
                "Кто ещё участвует в решении?",
            ]),
        ["en"] = new(
            Booking: "How many appointments do you have a week, and how many clients don't show up?",
            NewClients: "Where do new clients come from today?",
            SiteOwner: "Who looks after the website now, and can you update it yourselves?",
            WhatsApp: "Do clients write to you on WhatsApp? Who answers them?",
            General:
            [
                "How do clients book or contact you today?",
                "What takes most of your time on the phone and in admin work?",
                "What systems or apps do you use now (calendar, Excel, a booking app)?",
                "Have you had a website or a system before? What didn't work?",
                "What would you most like to improve first?",
                "What budget do you have in mind?",
                "By when would you like it working?",
                "Who else takes part in the decision?",
            ]),
    };

    private sealed record ProposalSet(string Hello, string HelloName, string Thanks, string Agreed, string Offer, string Days, string Reply, string Bye);

    // Thanks: {0} = the meeting date
    private static readonly Dictionary<string, ProposalSet> ProposalTexts = new()
    {
        ["he"] = new("שלום,", "שלום {0},", "תודה על הפגישה ב-{0}.", "מה שסיכמנו:", "ההצעה שלי:", "ימים",
            "אשמח לשמוע מה דעתך, ואם צריך לשנות משהו.", "בברכה,"),
        ["ru"] = new("Здравствуйте!", "Здравствуйте, {0}!", "Спасибо за встречу {0}.", "О чём мы договорились:", "Что я предлагаю:", "дней",
            "Буду рад услышать ваше мнение и что стоит изменить.", "С уважением,"),
        ["en"] = new("Hi,", "Hi {0},", "Thank you for the meeting on {0}.", "What we agreed:", "What I propose:", "days",
            "I'd be glad to hear what you think and what to change.", "Best regards,"),
    };
}
