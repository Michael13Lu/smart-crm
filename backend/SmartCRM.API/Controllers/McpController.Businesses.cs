using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Services;
using SmartCRM.Core.Entities;

namespace SmartCRM.API.Controllers;

/// <summary>
/// The MCP tools that fill the outreach funnel: add businesses (one or a list, never twice), update them, and write
/// down a contact the user had with one. Nothing here sends anything to a business: the user writes to them himself.
/// "Do not contact" can be set by an assistant but only lifted by the user, in the app.
/// </summary>
public partial class McpController
{
    public const int MaxBatch = 50;
    /// <summary>Changes one key may make in 24 hours, so a runaway loop cannot flood the CRM.</summary>
    public const int MaxWritesPerDay = 1000;

    private static readonly string[] Channels = ["whatsapp", "phone", "email", "facebook", "instagram", "in_person", "other"];
    private static readonly string[] Outcomes =
        ["no_reply", "replied", "interested", "not_interested", "meeting_set", "proposal_sent", "won", "lost", "asked_not_to_contact"];

    // ── Tool descriptions ─────────────────────────────────────────

    /// <summary>The fields of a new business, shared by add_business and the items of add_businesses.</summary>
    private static (string, JsonObject, bool)[] NewBusinessFields() =>
    [
        ("name", Text("The business's name as it is written (Hebrew is fine)."), true),
        ("group", Text("Its group, by name, e.g. \"Clinics & dentists\" (search_businesses shows the groups in use). Unknown names are refused."), false),
        ("city", Text("City."), false),
        ("address", Text("Street address."), false),
        ("phone", Text("Phone as found; 050-123-4567 and +972 50 123 4567 are the same number."), false),
        ("email", Text("Email."), false),
        ("website", Text("Website, e.g. example.co.il."), false),
        ("instagram", Text("Instagram page URL."), false),
        ("facebook", Text("Facebook page URL."), false),
        ("googlePlaceId", Text("Google Maps place ID, when found on Google Maps."), false),
        ("language", Choice("Language to write to them in (default he).", "he", "ru", "en"), false),
        ("source", Text("Where it was found: google_maps, facebook, manual, muse… (default: the key's name)."), false),
        ("score", Number("How promising it looks, 0–100. Left out when characteristics give points in its group: the system counts it then."), false),
        ("problem", Text($"The visible problem that makes it a candidate, up to {ProspectsController.MaxProblem} characters."), false),
        ("offer", Text($"What the user could offer it, up to {ProspectsController.MaxProblem} characters (empty = the group's offer)."), false),
        ("status", Choice("Funnel stage (default Found).", Enum.GetNames<ProspectStatus>()), false),
        ("nextContactAt", Text("When to contact next, ISO 8601 (e.g. 2026-12-24T09:00:00Z)."), false),
        ("doNotContact", Bool("true = they asked not to be contacted (default false)."), false),
        ("note", Text($"A first note about it, saved under the business (up to {NotesController.MaxText} characters)."), false),
        ("allowDuplicate", Bool("Add it even though it looks like a business already in the list (only after the user said so)."), false),
        ("idempotencyKey", Text("Any unique string: calling again with the same key returns the first answer instead of adding twice."), false),
    ];

    private static IEnumerable<JsonObject> BusinessTools() =>
    [
        Tool("add_business", "Add a business",
            "Adds a business to the outreach funnel. Never adds it twice: when it is already in the list (same Google place, " +
            "same phone or website with a matching name or address, or the same name in the same city) the existing one is returned " +
            "with alreadyExists=true. One that only looks similar is not added: possibleDuplicate says which, ask the user. " +
            "Its website is not checked here; the user checks it in the app. Needs a key that may write businesses.",
            readOnly: false, NewBusinessFields()),
        Tool("add_businesses", "Add businesses",
            $"Adds up to {MaxBatch} businesses in one call, with the same fields and duplicate rules as add_business, also between " +
            "items of the same list. A bad item does not stop the others: each gets its own result (id and alreadyExists, or error). " +
            "Sending the same list again adds nothing new.",
            readOnly: false,
            ("businesses", new JsonObject
            {
                ["type"] = "array",
                ["description"] = $"1–{MaxBatch} businesses.",
                ["maxItems"] = MaxBatch,
                ["items"] = ObjectSchema(NewBusinessFields()),
            }, true)),
        Tool("update_business", "Update a business",
            "Changes only the fields given; null clears a field. Returns the business as get_business does. " +
            "doNotContact can only be set to true: only the user can lift it, in the app. Needs a key that may write businesses.",
            readOnly: false,
            ("id", Text("The business's id."), true),
            ("group", Text("Group by name, or null for none."), false),
            ("city", Text("City."), false),
            ("address", Text("Street address."), false),
            ("phone", Text("Phone."), false),
            ("email", Text("Email."), false),
            ("website", Text("Website."), false),
            ("instagram", Text("Instagram page URL."), false),
            ("facebook", Text("Facebook page URL."), false),
            ("score", Number("0–100."), false),
            ("problem", Text("The visible problem."), false),
            ("offer", Text("What to offer."), false),
            ("status", Choice("Funnel stage.", Enum.GetNames<ProspectStatus>()), false),
            ("nextContactAt", Text("When to contact next, ISO 8601, or null for none."), false),
            ("doNotContact", Bool("true = they asked not to be contacted."), false),
            ("allowDuplicate", Bool("Save even though the new phone, site or address matches another business (only after the user said so)."), false)),
        Tool("record_contact", "Record a contact",
            "Writes down in the business's log that the user wrote to or spoke with it (or it answered), so the history is kept. " +
            "Sends nothing. Updates lastContactAt, plans the next follow-up unless nextContactAt is given, and moves the funnel stage. " +
            "outcome asked_not_to_contact marks the business \"do not contact\". Needs a key that may write businesses.",
            readOnly: false,
            ("businessId", Text("The business's id."), true),
            ("channel", Choice("How.", Channels), true),
            ("direction", Choice("out = the user reached them (default), in = they reached the user.", "out", "in"), false),
            ("summary", Text("In short: what was written or said, and what they answered (up to 2000 characters)."), true),
            ("outcome", Choice("What came of it.", Outcomes), false),
            ("nextContactAt", Text("When the next step is, ISO 8601."), false),
            ("newStatus", Choice("New funnel stage, if it changed.", Enum.GetNames<ProspectStatus>()), false)),
    ];

    // ── add_business / add_businesses ─────────────────────────────

    private sealed record NewBusiness(SaveProspectRequest Request, string? PlaceId, bool DoNotContact, string? Note, string? IdempotencyKey, bool AllowDuplicate);

    /// <summary>One item's answer: Body is what the assistant reads; Error replaces it when the item was refused.</summary>
    private sealed record AddResult(string Name, JsonNode? Body, string? Error, bool Created, bool Existed);

    private async Task<object> AddBusiness(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "add or change businesses");
        var r = (await AddMany(c, [a], ct))[0];
        if (r.Error is not null) throw new ToolProblem(r.Error);
        return r.Body!;
    }

    private async Task<object> AddBusinesses(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "add or change businesses");
        if (a["businesses"] is not JsonArray list || list.Count == 0) throw new ToolProblem($"Give businesses: a list of 1–{MaxBatch}.");
        if (list.Count > MaxBatch) throw new ToolProblem($"At most {MaxBatch} businesses in one call: send the rest in another.");
        var results = await AddMany(c, list.Select(x => x as JsonObject).ToList(), ct);
        return new
        {
            count = results.Count,
            created = results.Count(r => r.Created),
            alreadyExisted = results.Count(r => r.Existed),
            notAdded = results.Count(r => !r.Created && !r.Existed),
            results = results.Select(r => r.Error is null ? r.Body : new JsonObject { ["name"] = r.Name, ["error"] = r.Error }),
        };
    }

    /// <summary>
    /// Adds the items one by one under the lock that web imports use, so two calls at once cannot both add a business.
    /// Each item is compared with the list and with the items before it.
    /// </summary>
    private async Task<List<AddResult>> AddMany(Caller c, List<JsonObject?> items, CancellationToken ct)
    {
        var groups = await db.ProspectGroups.AsNoTracking().ToListAsync(ct);
        var parsed = items.Select(item =>
        {
            try { return (item: item is null ? throw new ToolProblem("Each business must be an object with at least a name.") : ParseNewBusiness(c, item, groups), error: (string?)null); }
            catch (ToolProblem p) { return (item: (NewBusiness?)null, error: p.Message); }
        }).ToList();
        await CheckDailyLimit(c, parsed.Count(x => x.item is not null), ct);

        var now = DateTime.UtcNow;
        var results = new List<AddResult>(items.Count);
        await using var tx = await ProspectsController.LockProspectsAsync(db, ct);

        var rows = await db.Prospects.AsNoTracking()
            .Select(p => new { p.Id, p.Name, p.Phone, p.Website, p.Address, p.City, p.PlaceId, p.DoNotContact, p.Status }).ToListAsync(ct);
        var known = rows.Select(p => ProspectMatcher.Key(p.Id, p.Name, p.Phone, p.Website, p.Address, p.City)).ToList();
        var byId = rows.ToDictionary(p => p.Id, p => (p.Name, p.DoNotContact, Status: p.Status.ToString()));
        var byPlace = rows.Where(p => p.PlaceId != null).ToDictionary(p => p.PlaceId!, p => p.Id);
        var keysInCall = new HashSet<string>();
        // Groups (null = all businesses) whose characteristics give points: there the system counts the score
        var pointGroups = await db.ProspectTraits.AsNoTracking().Where(t => t.Weight > 0 && t.ProspectId == null).Select(t => t.GroupId).Distinct().ToListAsync(ct);
        var earlier = await IdempotentAnswers(c, "add_business", parsed.Select(x => x.item?.IdempotencyKey), ct);

        for (var i = 0; i < parsed.Count; i++)
        {
            var (item, error) = parsed[i];
            var name = item?.Request.Name ?? NameIn(items[i]);
            if (item is null) { results.Add(new(name, null, error, false, false)); continue; }
            if (item.IdempotencyKey is { } idem)
            {
                if (!keysInCall.Add(idem)) { results.Add(new(name, null, "The same idempotencyKey twice in one call.", false, false)); continue; }
                if (earlier.TryGetValue(idem, out var again)) { results.Add(new(name, again, null, false, true)); continue; }
            }

            // The same Google place, or the same business by phone, site, name and address
            var key = ProspectsController.KeyOf(item.Request, Guid.NewGuid());
            Guid? existingId = item.PlaceId is not null && byPlace.TryGetValue(item.PlaceId, out var placeOwner) ? placeOwner : null;
            string? reason = existingId is null ? null : "Same Google Maps place.";
            if (existingId is null && ProspectMatcher.Find(key, known) is { } match)
            {
                var other = known.First(k => k.Id == match.Id);
                // Same name in the same city with nothing that contradicts it is the same business too
                if (match.Kind == DuplicateKind.Exact || SameNameSameCity(key, other) || byId[match.Id].DoNotContact)
                {
                    existingId = match.Id;
                    reason = match.Reason;
                }
                else if (!item.AllowDuplicate)
                {
                    results.Add(new(name, new JsonObject
                    {
                        ["name"] = name,
                        ["created"] = false,
                        ["alreadyExists"] = false,
                        ["possibleDuplicate"] = new JsonObject { ["id"] = match.Id.ToString(), ["name"] = match.Name, ["reason"] = match.Reason },
                        ["hint"] = "Not added. Ask the user; if it is a different business, call again with allowDuplicate: true.",
                    }, null, false, false));
                    continue;
                }
            }
            if (existingId is { } eid)
            {
                var (existingName, dnc, status) = byId[eid];
                var body = new JsonObject
                {
                    ["id"] = eid.ToString(), ["name"] = existingName, ["status"] = status, ["alreadyExists"] = true, ["reason"] = reason,
                };
                if (dnc) body["doNotContact"] = true;
                results.Add(new(name, body, null, false, true));
                continue;
            }

            var p = new Prospect();
            var counted = pointGroups.Contains(null) || (item.Request.GroupId is { } itsGroup && pointGroups.Contains(itsGroup));
            var ignoredScore = counted && item.Request.Score is not null;
            ProspectsController.Apply(p, ignoredScore ? item.Request with { Score = null } : item.Request);
            if (item.PlaceId is not null)
            {
                p.PlaceId = item.PlaceId;
                p.PlaceLinkedAt = now;
                byPlace[item.PlaceId] = p.Id;
            }
            db.Prospects.Add(p);
            ProspectLog.AddSystemEntry(db, p.Id, ContactKind.Note, $"Added by the assistant “{c.TokenName}”.", now, c.UserId, Signature(c));
            if (item.DoNotContact) OutreachRules.MarkDoNotContact(p, $"Marked by the assistant “{c.TokenName}”", now);
            if (item.Note is { } note) db.Notes.Add(new Note { UserId = c.UserId, Text = note, Source = NoteSource.Assistant, ProspectId = p.Id });

            var created = new JsonObject
            {
                ["id"] = p.Id.ToString(), ["name"] = p.Name, ["status"] = p.Status.ToString(), ["alreadyExists"] = false, ["created"] = true,
            };
            if (p.DoNotContact) created["doNotContact"] = true;
            if (ignoredScore) created["scoreIgnored"] = "The score is counted from characteristics here: check them (get_check_queue) and use set_characteristics.";
            Audit(c, "add_business", "business", p.Id, p.Name, items.Count > 1 ? $"added (list of {items.Count})" : "added", item.IdempotencyKey, created);
            known.Add(key with { Id = p.Id });
            byId[p.Id] = (p.Name, p.DoNotContact, p.Status.ToString());
            results.Add(new(name, created, null, true, false));
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return results;
    }

    private NewBusiness ParseNewBusiness(Caller c, JsonObject a, List<ProspectGroup> groups)
    {
        var name = Str(a, "name") ?? throw new ToolProblem("Give the business's name.");
        if (name.Length > 200) throw new ToolProblem("The name can be up to 200 characters.");
        var groupId = Str(a, "group") is { } g ? GroupByName(groups, g) : (Guid?)null;
        var placeId = Str(a, "googlePlaceId");
        if (placeId is not null && !PlacesController.IsPlaceId(placeId)) throw new ToolProblem("googlePlaceId is not a Google place ID.");
        var (social, extra) = Social(Str(a, "instagram"), Str(a, "facebook"));
        var note = Str(a, "note");
        if (note is { Length: > NotesController.MaxText }) throw new ToolProblem($"A note can be up to {NotesController.MaxText} characters.");
        var idem = Str(a, "idempotencyKey");
        if (idem is { Length: > 100 }) throw new ToolProblem("idempotencyKey can be up to 100 characters.");

        var request = new SaveProspectRequest(
            name, groupId, Str(a, "city"), Str(a, "address"), Str(a, "phone"), Str(a, "website"), Str(a, "email"),
            social, null, Str(a, "language"), Str(a, "source") ?? c.TokenName, extra,
            StatusArg(a, "status") ?? ProspectStatus.Found, DateArg(a, "nextContactAt"), IntArg(a, "score"),
            Problem: Str(a, "problem"), Offer: Str(a, "offer"));
        if (ProspectsController.Validate(request) is { } error) throw new ToolProblem(error);
        return new(request, placeId, BoolArg(a, "doNotContact") ?? false, note, idem, BoolArg(a, "allowDuplicate") ?? false);
    }

    /// <summary>Same name key, same city, and no phone, site or address that says otherwise.</summary>
    private static bool SameNameSameCity(ProspectKey a, ProspectKey b) =>
        a.City is not null && a.City == b.City && a.Names.Intersect(b.Names).Any()
        && !Differ(a.Phone, b.Phone) && !Differ(a.Host, b.Host) && !Differ(a.Address, b.Address);

    private static bool Differ(string? x, string? y) => x is not null && y is not null && x != y;

    /// <summary>Earlier answers of this key and tool for these idempotency keys.</summary>
    private async Task<Dictionary<string, JsonNode>> IdempotentAnswers(Caller c, string tool, IEnumerable<string?> keys, CancellationToken ct)
    {
        var wanted = keys.OfType<string>().Distinct().ToList();
        if (wanted.Count == 0) return [];
        var rows = await db.AssistantActions.AsNoTracking()
            .Where(x => x.TokenId == c.TokenId && x.Tool == tool && x.IdempotencyKey != null && wanted.Contains(x.IdempotencyKey))
            .Select(x => new { x.IdempotencyKey, x.Result }).ToListAsync(ct);
        return rows.Where(x => x.Result is not null)
            .ToDictionary(x => x.IdempotencyKey!, x => JsonNode.Parse(x.Result!)!);
    }

    // ── update_business ───────────────────────────────────────────

    private static readonly string[] UpdatableFields =
        ["group", "city", "address", "phone", "email", "website", "instagram", "facebook", "score", "problem", "offer", "status", "nextContactAt", "doNotContact"];

    private async Task<object> UpdateBusiness(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "add or change businesses");
        RequireEditor(c, "add or change businesses");
        var id = GuidArg(a, "id") ?? throw new ToolProblem("Give the business's id from search_businesses.");
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new ToolProblem("No business with that id: look it up with search_businesses.");
        var changed = UpdatableFields.Where(a.ContainsKey).ToList();
        if (changed.Count == 0) throw new ToolProblem($"Nothing to change: give one or more of {string.Join(", ", UpdatableFields)}.");
        await CheckDailyLimit(c, 1, ct);

        string? Field(string name, string? current) => a.ContainsKey(name) ? Str(a, name) : current;
        var groupId = p.GroupId;
        if (a.ContainsKey("group"))
            groupId = Str(a, "group") is { } g ? GroupByName(await db.ProspectGroups.AsNoTracking().ToListAsync(ct), g) : (Guid?)null;
        var social = p.SocialUrl;
        if (a.ContainsKey("instagram") || a.ContainsKey("facebook"))
            social = Social(Str(a, "instagram"), Str(a, "facebook")).Url;
        int? score = p.Score;
        if (a.ContainsKey("score"))
        {
            score = IntArg(a, "score");
            if (score != p.Score && await ProspectPoints.AppliesAsync(db, p.Id, p.GroupId, ct))
                throw new ToolProblem("This business's score is counted from its characteristics with points: mark what you saw with set_characteristics instead.");
            if (score != p.Score && ProspectScorer.Total(p.ScoreNeed, p.ScoreValue, p.ScoreReach) is not null)
                throw new ToolProblem("This business's score is worked out from need, value and reach that the user set: it changes in the app.");
        }
        var status = a.ContainsKey("status") ? StatusArg(a, "status") ?? throw new ToolProblem("status cannot be cleared.") : p.Status;
        var next = a.ContainsKey("nextContactAt") ? DateArg(a, "nextContactAt") : p.NextContactAt;
        var markDoNotContact = false;
        if (a.ContainsKey("doNotContact"))
        {
            var dnc = BoolArg(a, "doNotContact") ?? throw new ToolProblem("doNotContact must be true or false.");
            if (!dnc && p.DoNotContact)
                throw new ToolProblem("They asked not to be contacted. Only the user can lift that, in the app, if they came back themselves.");
            markDoNotContact = dnc && !p.DoNotContact;
        }
        if (p.DoNotContact || markDoNotContact)
        {
            if (a.ContainsKey("nextContactAt") && next is not null)
                throw new ToolProblem("They asked not to be contacted: no next contact can be planned.");
            if (a.ContainsKey("status") && status is not (ProspectStatus.Lost or ProspectStatus.Won))
                throw new ToolProblem("They asked not to be contacted: the business stays Lost.");
        }

        var request = new SaveProspectRequest(
            p.Name, groupId, Field("city", p.City), Field("address", p.Address), Field("phone", p.Phone), Field("website", p.Website),
            Field("email", p.Email), social, p.ContactPerson, p.Language, p.Source, p.Notes, status, next, score,
            ScoreNeed: p.ScoreNeed, ScoreValue: p.ScoreValue, ScoreReach: p.ScoreReach, Rating: p.Rating, ReviewCount: p.ReviewCount,
            Country: p.Country, Problem: Field("problem", p.Problem), Offer: Field("offer", p.Offer),
            AllowDuplicate: BoolArg(a, "allowDuplicate") ?? false);
        if (ProspectsController.Validate(request) is { } error) throw new ToolProblem(error);

        // A new phone, site or address may make it the same as another business
        var key = ProspectsController.KeyOf(request, id);
        if (!ProspectMatcher.SameIdentity(key, ProspectMatcher.Key(p.Id, p.Name, p.Phone, p.Website, p.Address, p.City)))
        {
            var others = (await db.Prospects.AsNoTracking().Where(x => x.Id != id)
                    .Select(x => new { x.Id, x.Name, x.Phone, x.Website, x.Address, x.City }).ToListAsync(ct))
                .Select(x => ProspectMatcher.Key(x.Id, x.Name, x.Phone, x.Website, x.Address, x.City));
            if (ProspectMatcher.Find(key, others) is { } match && (match.Kind == DuplicateKind.Exact || !request.AllowDuplicate))
                throw new ToolProblem($"{match.Reason} (id {match.Id}). Nothing was changed."
                                      + (match.Kind == DuplicateKind.Possible ? " If it is a different business, call again with allowDuplicate: true." : ""));
        }

        var siteChanged = !string.Equals(ProspectsController.Clean(request.Website, 500), p.Website, StringComparison.OrdinalIgnoreCase);
        ProspectsController.Apply(p, request);
        if (siteChanged) ProspectsController.ClearAudit(p); // the old check was about another site; the user checks the new one in the app
        var now = DateTime.UtcNow;
        if (markDoNotContact)
        {
            OutreachRules.MarkDoNotContact(p, $"Marked by the assistant “{c.TokenName}”", now);
            ProspectLog.AddSystemEntry(db, p.Id, ContactKind.Note, $"Marked “do not contact” by the assistant “{c.TokenName}”.", now, c.UserId, Signature(c));
            await ProspectLog.CancelOpenMeetingsAsync(db, p, "They asked not to be contacted.", now, c.UserId, Signature(c));
        }
        Audit(c, "update_business", "business", p.Id, p.Name, "updated: " + string.Join(", ", changed));
        await db.SaveChangesAsync(ct);
        await ProspectPoints.RecalcAsync(db, [p.Id], ct);
        return await GetBusiness(c, new JsonObject { ["id"] = id.ToString() }, ct);
    }

    // ── record_contact ────────────────────────────────────────────

    private async Task<object> RecordContact(Caller c, JsonObject a, CancellationToken ct)
    {
        Require(c.Businesses, "write down contacts with businesses");
        RequireEditor(c, "write down contacts with businesses");
        var id = GuidArg(a, "businessId") ?? throw new ToolProblem("Give businessId from search_businesses.");
        var channel = OneOf(a, "channel", Channels) ?? throw new ToolProblem($"Give channel: {string.Join(", ", Channels)}.");
        var incoming = (OneOf(a, "direction", "out", "in") ?? "out") == "in";
        var summary = Str(a, "summary") ?? throw new ToolProblem("Give summary: what was written or said.");
        if (summary.Length > 2000) throw new ToolProblem("summary can be up to 2000 characters.");
        var said = OneOf(a, "outcome", Outcomes);
        var next = DateArg(a, "nextContactAt");
        var newStatus = StatusArg(a, "newStatus");
        var p = await db.Prospects.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new ToolProblem("No business with that id: look it up with search_businesses.");
        if (p.DoNotContact && said != "asked_not_to_contact")
            throw new ToolProblem("They asked not to be contacted. Only the user can lift that, in the app, if they came back themselves.");
        await CheckDailyLimit(c, 1, ct);

        var kind = channel switch { "phone" => ContactKind.Call, "in_person" => ContactKind.Visit, _ => ContactKind.Message };
        var outcome = said switch
        {
            "no_reply" => ContactOutcome.NoAnswer,
            "replied" => ContactOutcome.Replied,
            "interested" or "meeting_set" => ContactOutcome.Interested,
            "not_interested" => ContactOutcome.NotNow,
            "asked_not_to_contact" => ContactOutcome.Refused,
            null when incoming => ContactOutcome.Replied,
            _ => ContactOutcome.None,
        };
        newStatus ??= said switch
        {
            "meeting_set" => ProspectStatus.Meeting,
            "proposal_sent" => ProspectStatus.Proposal,
            "won" => ProspectStatus.Won,
            "lost" => ProspectStatus.Lost,
            _ => null,
        };

        var now = DateTime.UtcNow;
        var label = channel switch { "whatsapp" => "WhatsApp", "in_person" => "In person", "email" => "Email", _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(channel) };
        var text = $"{label}{(incoming ? ", they wrote first" : "")}: {summary}";
        var entry = new ProspectContact
        {
            ProspectId = id, Kind = kind, Outcome = outcome, OccurredAt = now, Text = text.Length > 2000 ? text[..2000] : text,
            CreatedById = c.UserId, CreatedByName = Signature(c),
        };
        db.ProspectContacts.Add(entry);
        OutreachRules.ApplyContact(p, kind, outcome, now, planFollowUp: next is null);
        if (outcome == ContactOutcome.Refused)
            await ProspectLog.CancelOpenMeetingsAsync(db, p, "They asked not to be contacted.", now, c.UserId, Signature(c));
        else
        {
            if (newStatus is { } s) p.Status = s;
            if (next is not null) p.NextContactAt = next;
            else if (p.Status is ProspectStatus.Won or ProspectStatus.Lost) p.NextContactAt = null; // nothing more to follow up
        }
        Audit(c, "record_contact", "contact", p.Id, p.Name, $"{label} {(incoming ? "in" : "out")}" + (said is null ? "" : $", {said}"));
        await db.SaveChangesAsync(ct);
        return new
        {
            contactId = entry.Id, businessId = p.Id, name = p.Name, status = p.Status.ToString(),
            lastContactAt = p.LastContactAt, nextContactAt = p.NextContactAt, doNotContact = p.DoNotContact,
        };
    }

    // ── Shared ────────────────────────────────────────────────────

    private static void Require(bool allowed, string what)
    {
        if (!allowed)
            throw new ToolProblem($"This key may not {what}. The user can allow it in Smart CRM → Settings → AI assistants.");
    }

    /// <summary>The same rule as on the site: only an Admin or a Manager adds and changes businesses, tasks and groups.</summary>
    private static void RequireEditor(Caller c, string what)
    {
        if (!c.Editor)
            throw new ToolProblem($"The user's role in Smart CRM may not {what}: only an Admin or a Manager can. An Admin can change the role in Settings → Users.");
    }

    /// <summary>How log entries made through a key are signed: "Muse (AI assistant)".</summary>
    private static string Signature(Caller c) => $"{c.TokenName} (AI assistant)";

    private async Task CheckDailyLimit(Caller c, int adding, CancellationToken ct)
    {
        if (adding == 0) return;
        var since = DateTime.UtcNow.AddDays(-1);
        var done = await db.AssistantActions.CountAsync(x => x.TokenId == c.TokenId && x.CreatedAt > since, ct);
        if (done + adding > MaxWritesPerDay)
            throw new ToolProblem($"This key made {done} changes in the last 24 hours; the limit is {MaxWritesPerDay}. Try again tomorrow or ask the user.");
    }

    private void Audit(Caller c, string tool, string type, Guid? id, string name, string summary, string? idempotencyKey = null, JsonNode? result = null) =>
        db.AssistantActions.Add(new AssistantAction
        {
            UserId = c.UserId, TokenId = c.TokenId, TokenName = c.TokenName, Tool = tool, ObjectType = type, ObjectId = id,
            ObjectName = name.Length > 200 ? name[..200] : name, Summary = summary.Length > 300 ? summary[..300] : summary,
            IdempotencyKey = idempotencyKey, Result = result?.ToJsonString(JsonOut),
        });

    private static Guid GroupByName(List<ProspectGroup> groups, string name)
    {
        var g = groups.FirstOrDefault(x => x.IsActive && string.Equals(x.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        return g?.Id ?? throw new ToolProblem($"No group \"{name}\". Groups: {string.Join(", ", groups.Where(x => x.IsActive).Select(x => x.Name))}.");
    }

    /// <summary>The card has one social link: Instagram first. The other one, if both are given, goes into the card's notes.</summary>
    private static (string? Url, string? Extra) Social(string? instagram, string? facebook)
    {
        foreach (var url in new[] { instagram, facebook })
            if (url is { Length: > 500 }) throw new ToolProblem("A page URL can be up to 500 characters.");
        return instagram is not null
            ? (instagram, facebook is null ? null : $"Facebook: {facebook}")
            : (facebook, null);
    }

    private static string NameIn(JsonObject? item) => item is null ? "(no name)" : Str(item, "name") ?? "(no name)";

    private static string? OneOf(JsonObject a, string name, params string[] values)
    {
        if (Str(a, name) is not { } s) return null;
        return values.FirstOrDefault(v => v.Equals(s, StringComparison.OrdinalIgnoreCase))
               ?? throw new ToolProblem($"{name} must be one of {string.Join(", ", values)}.");
    }

    private static ProspectStatus? StatusArg(JsonObject a, string name)
    {
        if (Str(a, name) is not { } s) return null;
        return Enum.TryParse<ProspectStatus>(s, ignoreCase: true, out var status) && Enum.IsDefined(status)
            ? status
            : throw new ToolProblem($"{name} must be one of {string.Join(", ", Enum.GetNames<ProspectStatus>())}.");
    }

    /// <summary>An ISO 8601 time, kept in UTC; a time without a zone is taken as UTC.</summary>
    private static DateTime? DateArg(JsonObject a, string name)
    {
        if (Str(a, name) is not { } s) return null;
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
            ? d.UtcDateTime
            : throw new ToolProblem($"{name} must be an ISO 8601 time, e.g. 2026-12-24T09:00:00Z.");
    }

    private static int? IntArg(JsonObject a, string name)
    {
        if (a[name] is null) return null;
        if (a[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d) && d == Math.Floor(d))
            return (int)d;
        throw new ToolProblem($"{name} must be a whole number.");
    }

    private static bool? BoolArg(JsonObject a, string name)
    {
        if (a[name] is null) return null;
        return a[name]!.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new ToolProblem($"{name} must be true or false."),
        };
    }

    private static JsonObject Bool(string description) => new() { ["type"] = "boolean", ["description"] = description };

    private static JsonObject ObjectSchema((string Name, JsonObject Schema, bool Required)[] fields)
    {
        var properties = new JsonObject();
        foreach (var f in fields) properties[f.Name] = f.Schema.DeepClone();
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray(fields.Where(f => f.Required).Select(f => (JsonNode)f.Name).ToArray()),
        };
    }
}
