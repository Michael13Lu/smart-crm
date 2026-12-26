namespace SmartCRM.Core.Entities;

/// <summary>How the business was reached (or what was written down).</summary>
public enum ContactKind { Message, Call, Visit, Meeting, Note }

/// <summary>
/// What came of a contact. None = nothing to say yet (a message just sent). Refused = they asked not to be contacted:
/// the business is marked "do not contact" and no more drafts are made for it.
/// </summary>
public enum ContactOutcome { None, NoAnswer, Replied, Interested, NotNow, Refused }

/// <summary>
/// One entry of the communication log of a business: a call, a message, a visit, a meeting step or a note.
/// Entries are never rewritten silently: an edit keeps who changed it and when.
/// </summary>
public class ProspectContact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProspectId { get; set; }
    public Prospect? Prospect { get; set; }
    public ContactKind Kind { get; set; }
    public ContactOutcome Outcome { get; set; } = ContactOutcome.None;
    /// <summary>When it happened (UTC).</summary>
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public string Text { get; set; } = string.Empty;
    /// <summary>Written by the system (meeting scheduled, moved…), not typed by a person.</summary>
    public bool Automatic { get; set; }
    /// <summary>The meeting this entry is about, if any.</summary>
    public Guid? MeetingId { get; set; }
    public string? CreatedById { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? EditedByName { get; set; }
    public DateTime? EditedAt { get; set; }
}

/// <summary>Scheduled = planned (not held yet); a move keeps the first date and is written to the log.</summary>
public enum MeetingState { Scheduled, Held, Cancelled, NoShow }

/// <summary>
/// A meeting or call with a business: prepared before (goal, facts, questions, what to offer),
/// summed up after (what was discussed and agreed, the next step).
/// </summary>
public class ProspectMeeting
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProspectId { get; set; }
    public Prospect? Prospect { get; set; }
    public MeetingState State { get; set; } = MeetingState.Scheduled;
    /// <summary>When it starts (UTC). Shown in Asia/Jerusalem.</summary>
    public DateTime StartsAt { get; set; }
    /// <summary>The date it was first planned for: moving the meeting does not erase it.</summary>
    public DateTime FirstStartsAt { get; set; }
    public int RescheduleCount { get; set; }
    public int DurationMinutes { get; set; } = 30;
    /// <summary>Address, "phone call" or a video link.</summary>
    public string? Location { get; set; }
    public string? Participants { get; set; }
    /// <summary>Language of the introduction and the questions ("he", "ru", "en").</summary>
    public string Language { get; set; } = "he";

    // Before
    public string? Goal { get; set; }
    /// <summary>What is known for sure: from the card, the site check and the log.</summary>
    public string? Facts { get; set; }
    /// <summary>What is only guessed and should be checked at the meeting.</summary>
    public string? Assumptions { get; set; }
    /// <summary>Who I am, how I can help, why we meet.</summary>
    public string? Intro { get; set; }
    /// <summary>One question per line.</summary>
    public string? Questions { get; set; }
    /// <summary>What to offer, from the catalogue, with prices.</summary>
    public string? Offers { get; set; }

    // After
    /// <summary>The short summary (תמצית): what was discussed, needs, answers.</summary>
    public string? Summary { get; set; }
    public string? Agreements { get; set; }
    public string? OpenQuestions { get; set; }
    /// <summary>Personal impressions: interest, doubts. Never used for the score.</summary>
    public string? Impressions { get; set; }
    public string? NextStep { get; set; }
    public DateTime? NextStepAt { get; set; }
    /// <summary>The task made for the next step.</summary>
    public Guid? NextStepTaskId { get; set; }
    public DateTime? HeldAt { get; set; }

    public string? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// One thing the user sells (a one-page site, online booking…), with a price range.
/// Meeting preparation picks the ones that answer what the site check found.
/// </summary>
public class ServiceOffer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>The heading it stands under in the price list: "Websites", "Social media".</summary>
    public string? Category { get; set; }
    /// <summary>The usual price.</summary>
    public decimal? PriceFrom { get; set; }
    public decimal? PriceTo { get; set; }
    /// <summary>The price for the first clients. While it is set, meetings and proposals use it instead of the usual one.</summary>
    public decimal? FirstPrice { get; set; }
    /// <summary>What is paid every month: support, a package.</summary>
    public decimal? MonthlyFrom { get; set; }
    public decimal? MonthlyTo { get; set; }
    public decimal? HourlyRate { get; set; }
    public string Currency { get; set; } = "ILS";
    /// <summary>Hours of work it takes, by estimate.</summary>
    public decimal? HoursFrom { get; set; }
    public decimal? HoursTo { get; set; }
    /// <summary>How many working days it usually takes.</summary>
    public int? Days { get; set; }
    /// <summary>What the client pays for besides: domain, messages, subscriptions.</summary>
    public string? Extras { get; set; }
    /// <summary>When and how it is paid, what is included.</summary>
    public string? Terms { get; set; }
    /// <summary>The user stands by these prices. A draft never reaches a client's proposal; assistants add and change only drafts.</summary>
    public bool Approved { get; set; }
    /// <summary>Problems it solves: ProspectFinding names, comma-separated ("NoWebsite,Outdated").</summary>
    public string Solves { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One change in the price list: who, when, what it was and what it became. Stays when the item is deleted.</summary>
public class PriceChange
{
    /// <summary>In Field for a new item and for a deleted one; otherwise Field is the changed property of ServiceOffer.</summary>
    public const string Added = "Added", Deleted = "Deleted";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OfferId { get; set; }
    public string OfferName { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    /// <summary>False = an assistant did it.</summary>
    public bool ByUser { get; set; }
    public string Field { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
