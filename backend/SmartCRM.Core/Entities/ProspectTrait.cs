namespace SmartCRM.Core.Entities;

public enum TraitKind
{
    YesNo,   // has it or not
    Number,  // e.g. how many staff
    Text,    // anything short
    Choice,  // one of the trait's options
}

/// <summary>
/// A characteristic the user defines to describe businesses ("Parking", "Works on Saturday", "Staff"): for all businesses,
/// for one group, or for one business only. A business without a value for it is "not checked", which is not "no".
/// </summary>
public class ProspectTrait
{
    public const int MaxName = 100;
    public const int MaxOptions = 30;
    public const int MaxOption = 100;
    public const int MaxWeight = 100;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public TraitKind Kind { get; set; }
    /// <summary>The allowed answers of a Choice trait, in order.</summary>
    public List<string> Options { get; set; } = [];
    /// <summary>Set: only the businesses of this group have it.</summary>
    public Guid? GroupId { get; set; }
    public ProspectGroup? Group { get; set; }
    /// <summary>Set: only this one business has it.</summary>
    public Guid? ProspectId { get; set; }
    public Prospect? Prospect { get; set; }
    /// <summary>The points an answer in <see cref="PointsFor"/> gives to the need of a business; 0 = it gives none.</summary>
    public int Weight { get; set; }
    /// <summary>The answers that mean the business needs the user, e.g. "no" for "Has a website".</summary>
    public List<string> PointsFor { get; set; } = [];
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ProspectTraitValue> Values { get; set; } = [];
}

/// <summary>What one business has for one characteristic. No row = not checked yet.</summary>
public class ProspectTraitValue
{
    public const int MaxValue = 500;
    public const int MaxSource = 300;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProspectId { get; set; }
    public Prospect? Prospect { get; set; }
    public Guid TraitId { get; set; }
    public ProspectTrait? Trait { get; set; }
    /// <summary>"yes"/"no", a number written with a dot, a text, or one of the options.</summary>
    public string Value { get; set; } = string.Empty;
    public string UpdatedByName { get; set; } = string.Empty;
    /// <summary>An AI assistant marked it, and no person has confirmed it since.</summary>
    public bool ByAssistant { get; set; }
    /// <summary>Where the assistant saw it (the website, Google Maps, reviews…); null when a person marked it.</summary>
    public string? Source { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
