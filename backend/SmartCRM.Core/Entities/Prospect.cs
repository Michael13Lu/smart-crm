namespace SmartCRM.Core.Entities;

/// <summary>Where a business is in the outreach funnel.</summary>
public enum ProspectStatus { Found, Researched, Contacted, Replied, Meeting, Proposal, Won, Lost }

/// <summary>The niches the outreach texts are written for.</summary>
public enum ProspectNiche { Clinic, Beauty, Professional, Auto, Other }

/// <summary>
/// A local business that might need software: found by hand (Google Maps, B144, Facebook…),
/// its website checked, a personal first message drafted, then followed up until it answers.
/// Becomes a client (Lead) when the conversation starts going somewhere.
/// </summary>
public class Prospect
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public ProspectNiche Niche { get; set; } = ProspectNiche.Other;
    public string? City { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Website { get; set; }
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

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
