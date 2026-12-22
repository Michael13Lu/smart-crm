using SmartCRM.Core.Entities;

namespace SmartCRM.API.Services;

/// <summary>
/// What a logged contact does to the business card: the contact count, the stage and the next follow-up.
/// One place, so "I contacted them", the log form and the meeting steps all follow the same rules.
/// </summary>
public static class OutreachRules
{
    /// <summary>Days until the next contact after a message without an answer.</summary>
    public const int FollowUpDays = 4;
    /// <summary>"Not now": ask again in about a month.</summary>
    public const int NotNowDays = 30;

    /// <summary>
    /// The number for a wa.me link, or null. In Israel only a mobile number (05…) has WhatsApp; abroad a number written
    /// with its country code (+44…) is taken as it is.
    /// </summary>
    public static string? WhatsAppNumber(string? phone, string? country)
    {
        var raw = (phone ?? "").Trim();
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (Countries.IsIsrael(country) || digits.StartsWith("972"))
        {
            if (digits.StartsWith("972")) digits = "0" + digits[3..];
            return digits.StartsWith("05") && digits.Length == 10 ? "972" + digits[1..] : null;
        }
        return raw.StartsWith('+') && digits.Length is >= 8 and <= 15 ? digits : null;
    }

    public static bool ReachesThem(ContactKind kind) => kind is ContactKind.Message or ContactKind.Call or ContactKind.Visit;

    /// <param name="planFollowUp">false = leave the next contact date as it is.</param>
    public static void ApplyContact(Prospect p, ContactKind kind, ContactOutcome outcome, DateTime now, bool planFollowUp = true)
    {
        if (ReachesThem(kind))
        {
            p.ContactCount++;
            p.LastContactAt = now;
            if (p.Status is ProspectStatus.Found or ProspectStatus.Researched) p.Status = ProspectStatus.Contacted;
        }
        if ((outcome is ContactOutcome.Replied or ContactOutcome.Interested or ContactOutcome.NotNow)
            && (p.Status is ProspectStatus.Found or ProspectStatus.Researched or ProspectStatus.Contacted))
            p.Status = ProspectStatus.Replied;

        if (outcome == ContactOutcome.Refused) MarkDoNotContact(p, "Refused", now);
        else if (!p.DoNotContact && planFollowUp)
        {
            var next = outcome switch
            {
                ContactOutcome.NotNow => now.AddDays(NotNowDays),
                // They answered: the next move is mine, tomorrow at the latest.
                ContactOutcome.Replied or ContactOutcome.Interested => now.AddDays(1),
                _ when ReachesThem(kind) => now.AddDays(FollowUpDays),
                _ => p.NextContactAt,
            };
            p.NextContactAt = next;
        }
        p.UpdatedAt = now;
    }

    /// <summary>They asked not to be contacted: lost, no follow-up, no more drafts. Kept in the list so a search or an
    /// import never brings them back as a new business.</summary>
    public static void MarkDoNotContact(Prospect p, string? reason, DateTime now)
    {
        if (!p.DoNotContact) p.DoNotContactAt = now;
        p.DoNotContact = true;
        p.DoNotContactReason = string.IsNullOrWhiteSpace(reason) ? p.DoNotContactReason ?? "Asked not to be contacted" : reason.Trim()[..Math.Min(reason.Trim().Length, 300)];
        p.NextContactAt = null;
        if (p.Status != ProspectStatus.Won) p.Status = ProspectStatus.Lost;
        p.UpdatedAt = now;
    }

    public const string DoNotContactMessage = "They asked not to be contacted. Remove the mark first if they came back themselves.";
}
