using Microsoft.EntityFrameworkCore;
using SmartCRM.API.Controllers;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>What a new card says: checked by <see cref="TraitIdeaRules.CreateAsync"/>.</summary>
public record NewTraitIdea(string? Name, string? Kind, List<string>? Options, string? Why, string? HowToCheck,
    int Weight = 0, List<string>? PointsFor = null);

/// <summary>
/// The rules of the brainstorm boards, shared by the site and the MCP tools: what a valid card is, that a name is on a
/// board once and is not already a characteristic of its businesses, where a new card goes, and how an argument is added.
/// Only a person accepts or rejects a card (the site); an assistant proposes and argues.
/// </summary>
public static class TraitIdeaRules
{
    public const int MaxIdeas = 200;
    public const int MaxPosition = 100_000;
    /// <summary>The size of a card on the canvas (as the site draws it), to put a new one where it covers no other.</summary>
    private const int CardW = 240, CardH = 150, Gap = 24;

    /// <summary>The checked text of a card, or the problem with it.</summary>
    public static string? CheckCard(string? why, string? howToCheck, out string? cleanWhy, out string? cleanHow)
    {
        cleanWhy = string.IsNullOrWhiteSpace(why) ? null : why.Trim();
        cleanHow = string.IsNullOrWhiteSpace(howToCheck) ? null : howToCheck.Trim();
        if (cleanWhy is { Length: > TraitIdea.MaxWhy }) return $"“Why it matters” can be up to {TraitIdea.MaxWhy} characters.";
        if (cleanHow is { Length: > TraitIdea.MaxHowToCheck }) return $"“How to check” can be up to {TraitIdea.MaxHowToCheck} characters.";
        return null;
    }

    /// <summary>The problem with what a card says (name, kind, options, texts), or null.</summary>
    public static string? Check(NewTraitIdea card, out TraitKind kind, out List<string> options, out string? why, out string? how)
    {
        (kind, options, why, how) = (TraitKind.YesNo, [], null, null);
        if (ProspectTraitRules.ParseKind(card.Kind ?? "yes_no") is not { } k) return $"The kind is one of: {string.Join(", ", ProspectTraitRules.KindNames)}.";
        kind = k;
        return ProspectTraitRules.CheckDefinition(card.Name, kind, card.Options, out options)
               ?? CheckCard(card.Why, card.HowToCheck, out why, out how)
               ?? ProspectPoints.Check(kind, options, card.Weight, card.PointsFor, out _);
    }

    /// <summary>The card with this name on a board, if there is one.</summary>
    public static Task<TraitIdea?> NamedAsync(AppDbContext db, string name, Guid? groupId, Guid? except, CancellationToken ct)
    {
        var lower = name.Trim().ToLower();
        return db.TraitIdeas.AsNoTracking().FirstOrDefaultAsync(i => i.GroupId == groupId && i.Id != except && i.Name.ToLower() == lower, ct);
    }

    /// <summary>Why this name cannot go on the board: a card with it is there, or these businesses already have such a characteristic.</summary>
    public static async Task<string?> ClashAsync(AppDbContext db, string name, Guid? groupId, Guid? except, CancellationToken ct)
    {
        if (await NamedAsync(db, name, groupId, except, ct) is { } card)
            return card.Status switch
            {
                TraitIdeaStatus.Rejected => $"“{card.Name}” is already on the board, rejected: {card.Reason}. Reopen that card to discuss it again.",
                TraitIdeaStatus.Accepted when card.TraitId is not null => $"“{card.Name}” was already accepted on this board.",
                _ => $"“{card.Name}” is already on the board.",
            };
        if (await ProspectTraitRules.SameNameAsync(db, name, groupId, null, null, ct) is { } same)
            return $"There is already a characteristic “{same.Name}” ({ProspectTraitsController.Where(same)}).";
        return null;
    }

    /// <summary>
    /// Puts a card on a board (groupId null = all businesses), or says why not. Without a position it goes to the free
    /// place nearest the board's start.
    /// </summary>
    public static async Task<(TraitIdea? Idea, string? Error)> CreateAsync(AppDbContext db, NewTraitIdea card, Guid? groupId,
        string proposedBy, bool byAssistant, int? x, int? y, CancellationToken ct)
    {
        if (Check(card, out var kind, out var options, out var why, out var how) is { } bad) return (null, bad);

        await using var tx = await ProspectTraitRules.LockAsync(db, ct);
        if (groupId is { } g && !await db.ProspectGroups.AnyAsync(p => p.Id == g, ct)) return (null, "No such group.");
        var others = await db.TraitIdeas.AsNoTracking().Where(i => i.GroupId == groupId).Select(i => new { i.X, i.Y }).ToListAsync(ct);
        if (others.Count >= MaxIdeas) return (null, $"This board already has {MaxIdeas} cards: delete the ones you no longer need.");
        if (await ClashAsync(db, card.Name!, groupId, null, ct) is { } clash) return (null, clash);

        var (px, py) = x is not null && y is not null
            ? (Math.Clamp(x.Value, -MaxPosition, MaxPosition), Math.Clamp(y.Value, -MaxPosition, MaxPosition))
            : FreeSpot(others.Select(o => (o.X, o.Y)).ToList());
        ProspectPoints.Check(kind, options, card.Weight, card.PointsFor, out var pointsFor);
        var idea = new TraitIdea
        {
            GroupId = groupId, Name = card.Name!.Trim(), Kind = kind, Options = options, Why = why, HowToCheck = how,
            Weight = card.Weight, PointsFor = pointsFor,
            ProposedBy = proposedBy[..Math.Min(proposedBy.Length, TraitIdea.MaxBy)], ByAssistant = byAssistant, X = px, Y = py,
        };
        db.TraitIdeas.Add(idea);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (idea, null);
    }

    /// <summary>The free place nearest the start of the board (0, 0), as the site picks one.</summary>
    public static (int X, int Y) FreeSpot(List<(int X, int Y)> cards)
    {
        bool Busy(int x, int y) => cards.Any(c => x < c.X + CardW + Gap && x + CardW + Gap > c.X && y < c.Y + CardH + Gap && y + CardH + Gap > c.Y);
        var spots = new List<(int X, int Y)>();
        for (var row = -5; row <= 5; row++)
            for (var col = -4; col <= 4; col++) spots.Add((col * (CardW + Gap), row * (CardH + Gap)));
        foreach (var s in spots.OrderBy(s => Math.Sqrt((double)s.X * s.X + (double)s.Y * s.Y)))
            if (!Busy(s.X, s.Y)) return s;
        return (0, (cards.Count == 0 ? 0 : cards.Max(c => c.Y)) + CardH + Gap);
    }

    /// <summary>Parses a stance: for, against or note (the default).</summary>
    public static TraitIdeaStance? Stance(string? s) =>
        Enum.TryParse<TraitIdeaStance>(s ?? "note", ignoreCase: true, out var stance) && Enum.IsDefined(stance) ? stance : null;

    /// <summary>Adds an argument to a card (tracked), or says why not. The first one moves a new card to "discussing".</summary>
    public static string? AddComment(AppDbContext db, TraitIdea idea, TraitIdeaStance stance, string? text, string author, bool byAssistant)
    {
        var clean = (text ?? "").Trim();
        if (clean.Length == 0) return "Write the argument first.";
        if (clean.Length > TraitIdeaComment.MaxText) return $"An argument can be up to {TraitIdeaComment.MaxText} characters.";
        db.TraitIdeaComments.Add(new TraitIdeaComment
        {
            IdeaId = idea.Id, Stance = stance, Text = clean, AuthorName = author[..Math.Min(author.Length, TraitIdea.MaxBy)], ByAssistant = byAssistant,
        });
        if (idea.Status == TraitIdeaStatus.Proposed) idea.Status = TraitIdeaStatus.Discussing;
        idea.UpdatedAt = DateTime.UtcNow;
        return null;
    }
}
