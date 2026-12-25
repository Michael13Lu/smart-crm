using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

public record DemoService(string? Title, string? Text);

/// <summary>A post of the example feed. Art picks the drawing: person, before_after, tip, review, video or steps.</summary>
public record DemoPost(string? Label, string? Text, string? Art);

/// <summary>Everything the example page shows. Language (he, ru, en) also sets its direction and button texts.</summary>
public record DemoContent(
    string? Language, string? Accent, string? Icon, string? BusinessName, string? Headline, string? About, string? Phone, string? Area,
    List<DemoService>? Services, List<DemoPost>? Posts, List<string>? Steps);

public record DemoDto(
    Guid Id, Guid? GroupId, string? GroupName, string Title, string Slug, bool IsPublished, DemoContent Content, DateTime UpdatedAt);

public record SaveDemoRequest(Guid? GroupId, string? Title, string? Slug, bool IsPublished, DemoContent? Content);

/// <summary>Example pages per group of businesses. Signed-in users manage them; a published one is read by anyone with its link.</summary>
[ApiController]
[Route("api/demos")]
[Authorize]
public partial class DemosController(AppDbContext db) : ControllerBase
{
    public static readonly string[] Languages = ["he", "ru", "en"];
    public static readonly string[] Accents = ["amber", "blue", "emerald", "rose", "violet"];
    public static readonly string[] Icons = ["bolt", "wrench", "scissors", "health", "food", "home", "star"];
    public static readonly string[] Arts = ["person", "before_after", "tip", "review", "video", "steps"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugShape();

    [HttpGet]
    public async Task<ActionResult<IEnumerable<DemoDto>>> GetAll([FromQuery] Guid? groupId, CancellationToken ct)
    {
        var demos = await db.Demos.AsNoTracking().Include(d => d.Group)
            .Where(d => groupId == null || d.GroupId == groupId || d.GroupId == null)
            .OrderBy(d => d.CreatedAt).ToListAsync(ct);
        return Ok(demos.Select(ToDto));
    }

    /// <summary>The page itself, for a visitor without an account: only what it shows, only while it is published.</summary>
    [HttpGet("public/{slug}")]
    [AllowAnonymous]
    public async Task<ActionResult<DemoContent>> Public(string slug, CancellationToken ct)
    {
        var content = await db.Demos.AsNoTracking().Where(d => d.Slug == slug && d.IsPublished).Select(d => d.Content).FirstOrDefaultAsync(ct);
        return content is null ? NotFound() : Ok(Parse(content));
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public Task<ActionResult<DemoDto>> Create([FromBody] SaveDemoRequest r, CancellationToken ct) => SaveAsync(null, r, ct);

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<DemoDto>> Update(Guid id, [FromBody] SaveDemoRequest r, CancellationToken ct)
    {
        var demo = await db.Demos.FirstOrDefaultAsync(d => d.Id == id, ct);
        return demo is null ? NotFound() : await SaveAsync(demo, r, ct);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await db.Demos.Where(d => d.Id == id).ExecuteDeleteAsync(ct) == 0 ? NotFound() : NoContent();

    private async Task<ActionResult<DemoDto>> SaveAsync(Demo? demo, SaveDemoRequest r, CancellationToken ct)
    {
        if (r.GroupId is { } g && !await db.ProspectGroups.AnyAsync(x => x.Id == g, ct)) return Problem400("This group no longer exists.");
        var isNew = demo is null;
        demo ??= new Demo();
        if (Apply(demo, r) is { } error) return Problem400(error);
        if (isNew) db.Demos.Add(demo);
        if (await TrySaveAsync(db, demo, ct) is { } problem) return Problem400(problem);
        await db.Entry(demo).Reference(d => d.Group).LoadAsync(ct);
        return Ok(ToDto(demo));
    }

    /// <summary>Checks the request and puts it on the demo; what is wrong comes back as text. Shared with the MCP tool save_demo.</summary>
    internal static string? Apply(Demo demo, SaveDemoRequest r)
    {
        var title = r.Title?.Trim() ?? "";
        if (title.Length is 0 or > Demo.MaxTitle) return $"Enter a name for the demo ({Demo.MaxTitle} characters at most).";
        var slug = r.Slug?.Trim().ToLowerInvariant() ?? "";
        if (slug.Length == 0) slug = demo.Slug.Length > 0 ? demo.Slug : $"demo-{Guid.NewGuid():N}"[..13];
        if (slug.Length is < 3 or > Demo.MaxSlug || !SlugShape().IsMatch(slug))
            return "The address may hold only English letters, digits and single hyphens (3 to 60 characters).";
        var (content, error) = Clean(r.Content);
        if (error is not null) return error;
        demo.GroupId = r.GroupId;
        demo.Title = title;
        demo.Slug = slug;
        demo.IsPublished = r.IsPublished;
        demo.Content = JsonSerializer.Serialize(content, Json);
        demo.UpdatedAt = DateTime.UtcNow;
        return null;
    }

    /// <summary>Saves; a taken address or a change made at the same moment comes back as text.</summary>
    internal static async Task<string?> TrySaveAsync(AppDbContext db, Demo demo, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return null; }
        catch (DbUpdateConcurrencyException) { return "This demo was just changed or deleted by someone else: open it again."; }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return $"Another demo already has the address \"{demo.Slug}\".";
        }
    }

    /// <summary>Trims the texts, drops empty rows and refuses what the page cannot show.</summary>
    private static (DemoContent? Content, string? Error) Clean(DemoContent? c)
    {
        if (c is null) return (null, "The demo has no content.");
        if (!Languages.Contains(c.Language)) return (null, $"Language must be one of: {string.Join(", ", Languages)}.");
        if (!Accents.Contains(c.Accent)) return (null, $"Color must be one of: {string.Join(", ", Accents)}.");
        if (!Icons.Contains(c.Icon)) return (null, $"Icon must be one of: {string.Join(", ", Icons)}.");
        static string T(string? s) => s?.Trim() ?? "";
        var services = (c.Services ?? []).Where(s => s is not null).Select(s => new DemoService(T(s.Title), T(s.Text))).Where(s => s.Title != "").ToList();
        var posts = (c.Posts ?? []).Where(p => p is not null).Select(p => new DemoPost(T(p.Label), T(p.Text), p.Art)).Where(p => p.Text != "").ToList();
        var steps = (c.Steps ?? []).Select(T).Where(s => s != "").ToList();
        var clean = new DemoContent(c.Language, c.Accent, c.Icon, T(c.BusinessName), T(c.Headline), T(c.About), T(c.Phone), T(c.Area), services, posts, steps);

        if (clean.BusinessName == "" || clean.Headline == "") return (null, "Enter the business name and the headline.");
        if (services.Count > 9 || posts.Count > 12 || steps.Count > 5) return (null, "Too many rows: 9 services, 12 posts and 5 steps at most.");
        if (posts.Any(p => !Arts.Contains(p.Art))) return (null, $"A post's picture must be one of: {string.Join(", ", Arts)}.");
        if (new[] { clean.BusinessName, clean.Phone, clean.Area }.Concat(services.Select(s => s.Title)).Concat(posts.Select(p => p.Label)).Any(s => s!.Length > 100))
            return (null, "A name, phone, area or title is too long (100 characters at most).");
        if (new[] { clean.Headline }.Concat(steps).Concat(services.Select(s => s.Text)).Any(s => s!.Length > 300))
            return (null, "The headline, a step or a service text is too long (300 characters at most).");
        if (new[] { clean.About }.Concat(posts.Select(p => p.Text)).Any(s => s!.Length > 1000))
            return (null, "A text is too long (1000 characters at most).");
        return (clean, null);
    }

    internal static DemoContent Parse(string json) => JsonSerializer.Deserialize<DemoContent>(json, Json)!;

    private static DemoDto ToDto(Demo d) => new(d.Id, d.GroupId, d.Group?.Name, d.Title, d.Slug, d.IsPublished, Parse(d.Content), d.UpdatedAt);

    private BadRequestObjectResult Problem400(string message) => BadRequest(new { message });
}
