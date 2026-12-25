using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools for the day's outreach: who to write to today (with the template message, the assistant's saved drafts
/// and channel links) and saving a personal draft that the user sees in the business's card. Nothing is ever sent from here:
/// the user sends the message himself and the assistant then writes the contact down with record_contact.
/// </summary>
public partial class McpController
{
    /// <summary>How many businesses get_outreach_queue gives by default.</summary>
    public const int DefaultQueue = 10;

    private static IEnumerable<JsonObject> OutreachTools() =>
    [
        Tool("get_outreach_queue", "Outreach queue",
            "Who to write to today and what to say: follow-ups due today or overdue first, then new businesses never contacted, best score first. " +
            "Each has its problem and offer, the group's offer in the business's language, a ready template message, saved drafts, " +
            "phone, e-mail, social page and a wa.me link for a mobile number. Businesses with no way to reach them come in noChannel. " +
            "Leaves out \"do not contact\", won and lost. Also says whether now is a good time to write in Israel. Nothing is sent.",
            readOnly: true,
            ("limit", Number($"How many, 1–{MaxListed} (default {DefaultQueue})."), false),
            ("group", Text("Only this group, by name."), false),
            ("city", Text("Only this city."), false),
            ("language", Choice("Only businesses written to in this language.", ProspectMessages.Languages), false),
            ("minScore", Number("Only businesses scored at least this, 0–100."), false),
            ("onlyDue", Bool("true (default): only follow-ups due today or overdue, and new businesses never contacted. false: every business still in the funnel."), false)),
        Tool("save_outreach_draft", "Save a message draft",
            "Saves a personal message for a business; the user sees it in the business's card with a copy button and sends it himself. " +
            "One draft of yours per business and channel: saving again replaces your own, never another assistant's (otherDrafts lists those: the user " +
            "chooses). Write each one for that business: the same text sent to many looks like spam. Does not change the status or the follow-up date: after the user " +
            "has sent it, write the contact down with record_contact. Refused for businesses that asked not to be contacted. " +
            "Needs a key that may add and change businesses.",
            readOnly: false,
            ("businessId", Text("The business (id from get_outreach_queue or search_businesses)."), true),
            ("text", Text($"The message, up to {ProspectDraft.MaxText} characters."), true),
            ("language", Choice("he, ru or en (default: the business's language).", ProspectMessages.Languages), false),
            ("channel", Choice("whatsapp (default), email, facebook, instagram or other.", ProspectDraft.Channels), false)),
    ];

    // ── get_outreach_queue ────────────────────────────────────────

    private async Task<object> GetOutreachQueue(Caller c, JsonObject a, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var localNow = IsraelTime.ToLocal(now);
        var startOfDay = IsraelTime.ToUtc(localNow.Date) ?? now.Date;
        var endOfDay = IsraelTime.ToUtc(localNow.Date.AddDays(1)) ?? startOfDay.AddDays(1);
        var limit = Math.Clamp(IntArg(a, "limit") ?? DefaultQueue, 1, MaxListed);

        var query = db.Prospects.AsNoTracking().Include(p => p.Group)
            .Where(p => !p.DoNotContact && p.Status != ProspectStatus.Won && p.Status != ProspectStatus.Lost);
        if (Str(a, "group") is { } group)
        {
            var g = group.ToLower();
            query = query.Where(p => p.Group != null && p.Group.Name.ToLower() == g);
        }
        if (Str(a, "city") is { } city)
        {
            var cl = city.ToLower();
            query = query.Where(p => p.City != null && p.City.ToLower() == cl);
        }
        if (OneOf(a, "language", ProspectMessages.Languages) is { } lang) query = query.Where(p => p.Language == lang);
        if (IntArg(a, "minScore") is { } min) query = query.Where(p => p.Score >= Math.Clamp(min, 0, 100));
        if (BoolArg(a, "onlyDue") ?? true)
            query = query.Where(p => (p.NextContactAt != null && p.NextContactAt < endOfDay)
                                     || (p.ContactCount == 0 && p.NextContactAt == null
                                         && (p.Status == ProspectStatus.Found || p.Status == ProspectStatus.Researched)));

        // Due follow-ups first (the longest waiting first), then the rest by score
        var ordered = query
            .OrderBy(p => p.NextContactAt != null && p.NextContactAt < endOfDay ? 0 : 1)
            .ThenBy(p => p.NextContactAt != null && p.NextContactAt < endOfDay ? p.NextContactAt : null)
            .ThenBy(p => p.Score == null).ThenByDescending(p => p.Score).ThenBy(p => p.CreatedAt);
        bool HasChannel(Prospect p) =>
            !string.IsNullOrWhiteSpace(p.Phone) || !string.IsNullOrWhiteSpace(p.Email) || !string.IsNullOrWhiteSpace(p.SocialUrl);

        var reachable = await ordered.Where(p => (p.Phone != null && p.Phone != "") || (p.Email != null && p.Email != "")
                                                 || (p.SocialUrl != null && p.SocialUrl != ""))
            .Take(limit).ToListAsync(ct);
        var noChannel = await ordered.Where(p => (p.Phone == null || p.Phone == "") && (p.Email == null || p.Email == "")
                                                 && (p.SocialUrl == null || p.SocialUrl == ""))
            .Take(limit).Select(p => new { p.Id, p.Name, Group = p.Group != null ? p.Group.Name : null, p.City, p.Website, p.Score })
            .ToListAsync(ct);

        var ids = reachable.Select(p => p.Id).ToList();
        var drafts = (await db.ProspectDrafts.AsNoTracking().Where(d => ids.Contains(d.ProspectId)).OrderByDescending(d => d.UpdatedAt).ToListAsync(ct))
            .ToLookup(d => d.ProspectId);
        var lastOutcomes = (await db.ProspectContacts.AsNoTracking()
                .Where(x => ids.Contains(x.ProspectId) && !x.Automatic
                            && (x.Kind == ContactKind.Message || x.Kind == ContactKind.Call || x.Kind == ContactKind.Visit))
                .Select(x => new { x.ProspectId, x.OccurredAt, x.Outcome })
                .ToListAsync(ct))
            .GroupBy(x => x.ProspectId).ToDictionary(g => g.Key, g => g.MaxBy(x => x.OccurredAt)!.Outcome);
        var points = await ProspectPoints.ForAsync(db, ids, ct);
        var sender = (await db.Users.AsNoTracking().Where(u => u.Id == c.UserId).Select(u => u.FullName).FirstOrDefaultAsync(ct))?.Trim() ?? "";

        return new
        {
            count = reachable.Count,
            sendingTime = SendingTime(localNow),
            queue = reachable.Where(HasChannel).Select(p =>
            {
                var due = p.NextContactAt < endOfDay;
                var wa = OutreachRules.WhatsAppNumber(p.Phone, p.Country);
                var suggestion = ProspectScorer.Suggest(p, now, points.GetValueOrDefault(p.Id));
                return new
                {
                    id = p.Id, name = p.Name, group = p.Group?.Name, city = p.City, language = p.Language,
                    status = p.Status.ToString(), score = p.Score,
                    scoreReasons = suggestion.Need.Reasons.Concat(suggestion.Value.Reasons).Concat(suggestion.Reach.Reasons).Take(8),
                    why = due ? (p.NextContactAt < startOfDay ? "follow-up overdue" : "follow-up due today") : p.ContactCount == 0 ? "new, never contacted" : "in the funnel",
                    problem = p.Problem, offer = p.Offer, groupOffer = ProspectMessages.Offer(p.Group, p.Language),
                    phone = p.Phone, email = p.Email, website = p.Website, websiteState = p.WebsiteState.ToString(), socialUrl = p.SocialUrl,
                    contactPerson = p.ContactPerson,
                    whatsappLink = wa is null ? null : $"https://wa.me/{wa}",
                    lastContactAt = p.LastContactAt, nextContactAt = p.NextContactAt, contactCount = p.ContactCount,
                    lastOutcome = lastOutcomes.TryGetValue(p.Id, out var o) ? o.ToString() : null,
                    templateMessage = ProspectMessages.Build(p, p.Language, p.ContactCount > 0 ? "followup" : "first", sender, now),
                    drafts = drafts[p.Id].Select(d => new { channel = d.Channel, language = d.Language, text = d.Text, savedAt = d.UpdatedAt, by = d.AuthorName }),
                };
            }),
            noChannel = noChannel.Select(p => new
            {
                id = p.Id, name = p.Name, group = p.Group, city = p.City, website = p.Website, score = p.Score,
                reason = "No phone, e-mail or social page: find a way to reach them first (update_business).",
            }),
        };
    }

    /// <summary>Whether now is a polite time to write to a business in Israel: not at night, not on Shabbat.</summary>
    private static object SendingTime(DateTime localNow)
    {
        var shabbat = (localNow.DayOfWeek == DayOfWeek.Friday && localNow.Hour >= 14)
                      || (localNow.DayOfWeek == DayOfWeek.Saturday && localNow.Hour < 20);
        var night = localNow.Hour < 9 || localNow.Hour >= 20;
        return new
        {
            israelTime = localNow.ToString("yyyy-MM-dd HH:mm"),
            goodTime = !shabbat && !night,
            note = shabbat ? "It is Shabbat in Israel: prepare the messages now and send them on Saturday evening or Sunday."
                : night ? "It is late or early in Israel: better send between 9:00 and 20:00." : null,
        };
    }

    // ── save_outreach_draft ───────────────────────────────────────

    private async Task<object> SaveOutreachDraft(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "prepare messages for businesses");
        var id = GuidArg(a, "businessId") ?? throw new ToolProblem("Give the business's id from get_outreach_queue.");
        var text = Str(a, "text") ?? throw new ToolProblem("Give the message text.");
        if (text.Length > ProspectDraft.MaxText) throw new ToolProblem($"The message can be up to {ProspectDraft.MaxText} characters.");
        var channel = OneOf(a, "channel", ProspectDraft.Channels) ?? "whatsapp";
        var p = await db.Prospects.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.Id, x.Name, x.Language, x.DoNotContact }).FirstOrDefaultAsync(ct)
                ?? throw new ToolProblem("No business with that id: look it up with search_businesses.");
        if (p.DoNotContact) throw new ToolProblem("This business asked not to be contacted: no drafts for it.");
        var language = OneOf(a, "language", ProspectMessages.Languages) ?? p.Language;
        await CheckDailyLimit(c, 1, ct);

        var author = Signature(c);
        var others = await db.ProspectDrafts.AsNoTracking().Where(d => d.ProspectId == id && d.AuthorName != author)
            .OrderByDescending(d => d.UpdatedAt).Select(d => new { channel = d.Channel, by = d.AuthorName, text = d.Text }).ToListAsync(ct);
        var sameText = await db.ProspectDrafts.CountAsync(d => d.ProspectId != id && d.Text == text, ct);
        var now = DateTime.UtcNow;
        for (var attempt = 0; ; attempt++)
        {
            var draft = await db.ProspectDrafts.FirstOrDefaultAsync(d => d.ProspectId == id && d.Channel == channel && d.AuthorName == author, ct);
            var replaced = draft is not null;
            if (draft is null)
            {
                draft = new ProspectDraft { ProspectId = id, Channel = channel, AuthorName = author, CreatedAt = now };
                db.ProspectDrafts.Add(draft);
            }
            draft.Language = language;
            draft.Text = text;
            draft.UpdatedAt = now;
            Audit(c, "save_outreach_draft", "business", id, p.Name, $"{(replaced ? "replaced" : "saved")} a {channel} draft ({language})");
            try
            {
                await db.SaveChangesAsync(ct);
                return new
                {
                    id = draft.Id, businessId = id, business = p.Name, channel, language, savedAt = now, replaced,
                    otherDrafts = others.Count > 0 ? others : null,
                    note = sameText > 0
                        ? $"The same text is saved for {sameText} more {(sameText == 1 ? "business" : "businesses")}: add what you know about this one, or tell the user it is a general message."
                        : null,
                };
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Another call of the same assistant saved its first draft for this channel at the same moment: replace that one instead
                db.ChangeTracker.Clear();
            }
        }
    }
}
