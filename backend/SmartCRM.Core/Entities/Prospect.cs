namespace SmartCRM.Core.Entities;

/// <summary>Where a business is in the outreach funnel.</summary>
public enum ProspectStatus { Found, Researched, Contacted, Replied, Meeting, Proposal, Won, Lost }

/// <summary>
/// What is known about the business's own website. An empty Website field alone proves nothing:
/// Unknown = nobody looked yet, NotFound = looked (see where and when) and found none, Listed = the address is filled in.
/// </summary>
public enum WebsiteState { Unknown, NotFound, Listed }

/// <summary>
/// A group of businesses the user works with (clinics, garages…): its own offer text per language.
/// Groups are added, renamed and archived freely; an archived group keeps its businesses but is hidden from new work.
/// </summary>
public class ProspectGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    /// <summary>Clients of this kind book appointments, so a site without online booking is worth mentioning.</summary>
    public bool NeedsBooking { get; set; }
    /// <summary>How much such businesses can usually pay for software, 0–100 (a clinic more than a kiosk). Null = unknown.</summary>
    public int? TypicalValue { get; set; }
    /// <summary>What to offer this kind of business, one sentence per language. Empty = a general offer.</summary>
    public string? OfferHe { get; set; }
    public string? OfferRu { get; set; }
    public string? OfferEn { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Prospect> Prospects { get; set; } = [];
}

/// <summary>
/// A local business that might need software: found by hand (Google Maps, B144, Facebook…),
/// its website checked, a personal first message drafted, then followed up until it answers.
/// Becomes a client (Lead) when the conversation starts going somewhere.
/// </summary>
public class Prospect
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public Guid? GroupId { get; set; }
    public ProspectGroup? Group { get; set; }
    /// <summary>Empty means Israel, where almost every business in the list is.</summary>
    public string? Country { get; set; }
    public string? City { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Website { get; set; }
    /// <summary>Listed whenever Website is filled in; otherwise Unknown until someone looks for a site and finds none.</summary>
    public WebsiteState WebsiteState { get; set; } = WebsiteState.Unknown;
    /// <summary>When the site was looked for and not found (NotFound only).</summary>
    public DateTime? WebsiteSearchedAt { get; set; }
    /// <summary>Where it was looked for: "Google Maps", "Google search"… (NotFound only).</summary>
    public string? WebsiteSearchNote { get; set; }
    public string? Email { get; set; }
    /// <summary>Instagram / Facebook page, when there is no site.</summary>
    public string? SocialUrl { get; set; }
    public string? ContactPerson { get; set; }
    /// <summary>Language of the messages: "he", "ru" or "en".</summary>
    public string Language { get; set; } = "he";
    /// <summary>Where the business was found: Google Maps, B144, Facebook, referral…</summary>
    public string? Source { get; set; }
    public ProspectStatus Status { get; set; } = ProspectStatus.Found;
    public string? Notes { get; set; }
    /// <summary>The visible problem that makes the business a candidate: "no online booking, calls only".</summary>
    public string? Problem { get; set; }
    /// <summary>What to offer this business in particular, a note for the user. Drafted messages keep using the group's offer.</summary>
    public string? Offer { get; set; }
    /// <summary>How promising the business looks, 0–100 (null = not rated). With all three parts set it is computed from them.</summary>
    public int? Score { get; set; }
    /// <summary>The score as set by hand: it comes back when no characteristic gives points any more.</summary>
    public int? ScoreByHand { get; set; }
    /// <summary>The need counted from characteristics with points; set = <see cref="Score"/> is worked out by the system.</summary>
    public int? PointsNeed { get; set; }
    /// <summary>How much they need what I do, 0–100: no site, no booking, an old site…</summary>
    public int? ScoreNeed { get; set; }
    /// <summary>Whether they can pay, 0–100: kind of business, how busy it is.</summary>
    public int? ScoreValue { get; set; }
    /// <summary>How easy it is to reach the owner, 0–100: a mobile number, a contact person, a common language.</summary>
    public int? ScoreReach { get; set; }

    /// <summary>Google rating and number of reviews when the business was found (a sign of how busy it is).</summary>
    public decimal? Rating { get; set; }
    public int? ReviewCount { get; set; }

    /// <summary>They asked not to be contacted: no drafts, no follow-ups, never written to again.</summary>
    public bool DoNotContact { get; set; }
    public string? DoNotContactReason { get; set; }
    public DateTime? DoNotContactAt { get; set; }

    /// <summary>
    /// Google Maps place ID: the only Google content the CRM keeps (Google allows storing it indefinitely).
    /// Lets a Google search mark this business as "already in the list" or "asked not to be contacted".
    /// </summary>
    public string? PlaceId { get; set; }
    /// <summary>When the place ID was linked: Google suggests refreshing IDs older than 12 months.</summary>
    public DateTime? PlaceLinkedAt { get; set; }

    // Website check (null = not checked)
    public DateTime? AuditedAt { get; set; }
    public bool? SiteReachable { get; set; }
    public bool? Https { get; set; }
    public bool? MobileFriendly { get; set; }
    public bool? HasBooking { get; set; }
    public bool? HasContactForm { get; set; }
    public bool? HasWhatsApp { get; set; }
    public int? CopyrightYear { get; set; }
    public string? AuditError { get; set; }

    public int ContactCount { get; set; }
    public DateTime? LastContactAt { get; set; }
    public DateTime? NextContactAt { get; set; }

    /// <summary>The client card made from this business, if any.</summary>
    public Guid? LeadId { get; set; }
    public Lead? Lead { get; set; }

    public ICollection<ProspectContact> Contacts { get; set; } = [];
    public ICollection<ProspectMeeting> Meetings { get; set; } = [];
    public ICollection<ProspectDraft> Drafts { get; set; } = [];
    /// <summary>What it has for the user's characteristics (only those checked).</summary>
    public ICollection<ProspectTraitValue> TraitValues { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A personal message an AI assistant prepared for a business, one per channel and assistant (one never replaces another's): the user reads it in the business's card,
/// copies it and sends it himself. Saving a draft is not a contact: the status and the follow-up date stay as they were.
/// </summary>
public class ProspectDraft
{
    public static readonly string[] Channels = ["whatsapp", "email", "facebook", "instagram", "other"];
    public const int MaxText = 2000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProspectId { get; set; }
    public Prospect? Prospect { get; set; }
    /// <summary>whatsapp, email, facebook, instagram or other.</summary>
    public string Channel { get; set; } = "whatsapp";
    /// <summary>"he", "ru" or "en".</summary>
    public string Language { get; set; } = "he";
    public string Text { get; set; } = string.Empty;
    /// <summary>Who prepared it: "Muse (AI assistant)".</summary>
    public string AuthorName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
