namespace SmartCRM.API.Services;

/// <summary>
/// What a language model found in one listing, with the scores the CRM counted from it. The model gives facts (what the
/// work is, the fair price, yes/no answers to fixed risk questions); the CRM turns them into the scores and the verdict,
/// so the same listing gets the same numbers and the verdict cannot contradict them.
/// </summary>
/// <param name="Verdict">"take", "careful" or "skip": counted by the CRM from <paramref name="Realism"/> and <paramref name="ConflictRisk"/>.</param>
/// <param name="Realism">0–100: how realistic the budget and deadline are for the work asked (100 = fair); from the fair price
/// against the budget, or the model's own estimate when the listing states no budget.</param>
/// <param name="ConflictRisk">0–100: how likely a dispute, endless changes or a bad review are; the sum of <paramref name="RiskFactors"/>.</param>
/// <param name="FairPrice">What the work would really cost and take: the model's amounts in the listing's currency,
/// the dollars beside them counted by the CRM (models get currency sums wrong), then the time.</param>
/// <param name="Scope">What the developer must deliver, item by item.</param>
/// <param name="RedFlags">Why it is risky, in the model's words.</param>
/// <param name="HiddenRequirements">Conditions easy to miss, e.g. "start the proposal with the word ORANGE".</param>
/// <param name="Advice">How to reply if the user still bids (e.g. offer only the first stage).</param>
/// <param name="Model">The model that answered.</param>
/// <param name="FallbackFrom">The user's chosen model when it could not answer and the fallback model did.</param>
/// <param name="FallbackReason">Why the chosen model did not answer (e.g. its free limit was used up).</param>
/// <param name="BudgetFit">The fair price against the client's budget, compared by the CRM: "within", "above" or
/// "below"; null when either is unknown or they are in different currencies.</param>
/// <param name="BudgetGap">By how many percent the fair price is above or below the budget.</param>
/// <param name="Provider">The provider of <paramref name="Model"/>: "groq" or "gemini".</param>
/// <param name="Language">The language of the text: "ru", "en" or "he".</param>
/// <param name="Brief">The task explained for a developer: what the client really needs, in plain words.</param>
/// <param name="Stack">Technologies the work needs (guessed ones are marked by the model).</param>
/// <param name="Level">"junior", "middle" or "senior": who can do it well.</param>
/// <param name="HoursMin">The model's estimate of the hours, lower end.</param>
/// <param name="EffectiveRate">What the budget pays per hour at that estimate, counted by the CRM.</param>
/// <param name="Examples">What a similar finished result looks like, each with a web search to see real ones.</param>
/// <param name="Questions">What to ask the client before bidding.</param>
/// <param name="RiskFactors">The risks that make up <paramref name="ConflictRisk"/>, each with its points ("no deadline +10").</param>
public sealed record JobAnalysis(
    string Verdict, int Realism, int ConflictRisk, string Summary, string FairPrice,
    IReadOnlyList<string> Scope, IReadOnlyList<string> RedFlags, IReadOnlyList<string> HiddenRequirements,
    string Advice, string Model, string? FallbackFrom = null, string? FallbackReason = null,
    string? BudgetFit = null, int? BudgetGap = null, string? Provider = null, string? Language = null,
    string? Brief = null, IReadOnlyList<string>? Stack = null, string? Level = null, string? LevelReason = null,
    int? HoursMin = null, int? HoursMax = null, string? EffectiveRate = null,
    IReadOnlyList<JobExample>? Examples = null, IReadOnlyList<string>? Questions = null,
    IReadOnlyList<string>? RiskFactors = null);

/// <summary>A sample of what is asked: how it looks or a well-known product like it, and a web search to see real ones.</summary>
public sealed record JobExample(string Title, string Search);

/// <summary>Everything the model is given about one listing.</summary>
/// <param name="ShortText">The listing's text as the CRM got it (from the platform's API or feed, or from an email).</param>
/// <param name="ShortTextIsFull">True when <paramref name="ShortText"/> is the whole description (an API or a feed), false
/// when it is only the start of it (an email alert).</param>
/// <param name="Language">The language to answer in: a key of <see cref="JobAnalysisLanguages.Names"/>.</param>
public sealed record JobAnalysisInput(
    string Source, string Url, string Title, string BudgetText, int? BidCount, DateTime PostedAt,
    string? ShortText, string? FullText, IReadOnlyList<string> UserSkills, DateTime NowUtc, JobBudget? Budget = null,
    string Language = JobAnalysisLanguages.Default, bool ShortTextIsFull = false);

/// <summary>The listing's budget as numbers, for counting dollars and comparing with the fair price in code.</summary>
/// <param name="Type">"fixed", "hourly" or "monthly".</param>
/// <param name="UsdRate">Dollars for one unit of <paramref name="Currency"/> (the platform's own rate); null if unknown.</param>
public sealed record JobBudget(string Type, decimal? Min, decimal? Max, string Currency, decimal? UsdRate);

/// <summary>The languages the check can be written in.</summary>
public static class JobAnalysisLanguages
{
    public const string Default = "ru";

    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["ru"] = "Russian",
        ["en"] = "English",
        ["he"] = "Hebrew",
    };

    public static string Of(string? code) => code is not null && Names.ContainsKey(code) ? code : Default;
}

/// <summary>A failure shown to the user as it is (no key, limit reached, the model did not answer).</summary>
/// <param name="TryAnotherModel">Another model of the same provider may still answer (limit of this model, model
/// unavailable, unreadable answer); false when none can (the key is refused, the server cannot be reached).
/// A model of another provider is asked either way.</param>
public sealed class JobAnalysisException(string message, bool tryAnotherModel = true, Exception? inner = null, bool limitReached = false)
    : Exception(message, inner)
{
    public bool TryAnotherModel { get; } = tryAnotherModel;
    /// <summary>The free limit is used up: the same request may work later.</summary>
    public bool LimitReached { get; } = limitReached;
}

/// <summary>Reads a listing with a language model of one provider. Swapped for a fake in tests.</summary>
public interface IJobAnalyzer
{
    /// <summary>"groq" or "gemini": what the user's settings store.</summary>
    string Provider { get; }
    /// <summary>The provider's name for people ("Groq").</summary>
    string Name { get; }
    /// <summary>The environment variable with the provider's key (set in the hosting settings only).</summary>
    string KeyVariable { get; }
    /// <summary>False without the key: the provider is then shown as not set up.</summary>
    bool IsConfigured { get; }
    /// <summary>The model used when the user has not chosen one.</summary>
    string DefaultModel { get; }
    /// <summary>The automatic fallback: the first of these the key can use (and not the main model).</summary>
    IReadOnlyList<string> FallbackPreference { get; }
    Task<JobAnalysis> AnalyzeAsync(JobAnalysisInput input, string model, CancellationToken ct = default);
    /// <summary>A first message to the client with the user's questions (plain text).</summary>
    Task<string> WriteLetterAsync(ClientLetterInput input, string model, CancellationToken ct = default);
    /// <summary>The chat models the key can use now, by id; empty when they could not be read.</summary>
    Task<IReadOnlyList<string>> ModelsAsync(CancellationToken ct = default);
    /// <summary>One question answered with a JSON object (the text of it, not checked).</summary>
    Task<string> AskJsonAsync(string system, string user, string model, CancellationToken ct = default);
    /// <summary>A free conversation (plain text): the instructions, then the turns in order, the user's last.</summary>
    Task<string> ChatAsync(string system, IReadOnlyList<ChatTurn> turns, string model, CancellationToken ct = default);
}

/// <param name="Role">"user" or "assistant".</param>
public sealed record ChatTurn(string Role, string Text);

/// <summary>All the providers the server knows, Groq (the default) first.</summary>
public sealed class JobAnalyzers(IEnumerable<IJobAnalyzer> analyzers)
{
    public const string DefaultProvider = "groq";

    public IReadOnlyList<IJobAnalyzer> All { get; } = analyzers
        .GroupBy(a => a.Provider).Select(g => g.Last())
        .OrderBy(a => a.Provider == DefaultProvider ? 0 : 1).ThenBy(a => a.Provider, StringComparer.Ordinal).ToList();

    /// <summary>The provider by its id; null (none saved) is the default one.</summary>
    public IJobAnalyzer? Find(string? provider) => All.FirstOrDefault(a => a.Provider == (provider ?? DefaultProvider));

    public IJobAnalyzer Default => Find(DefaultProvider) ?? All[0];
}

/// <summary>A model of one provider.</summary>
public sealed record ModelChoice(IJobAnalyzer Analyzer, string Model)
{
    public override string ToString() => $"{Analyzer.Name} {Model}";
}

/// <summary>
/// The user's choice of model and the fallback: when the chosen model is out of its free limit or fails,
/// the fallback model (of the same provider or another one) is asked once, and the answer says so.
/// </summary>
public static class JobAnalysisModels
{
    public const int MaxModelId = 100;

    /// <summary>A model id as the providers write them ("openai/gpt-oss-120b", "gemini-2.5-flash").</summary>
    public static bool IsValidId(string id) =>
        id.Length is > 0 and <= MaxModelId && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '/' or ':');

    /// <summary>The automatic fallback for <paramref name="main"/> in its own provider; with no model list, the first preference that is not the main.</summary>
    public static string? DefaultFallback(string main, IReadOnlyList<string> available, IReadOnlyList<string> preference) =>
        preference.FirstOrDefault(m => m != main && (available.Count == 0 || available.Contains(m)));

    /// <summary>
    /// The user's main model and the fallback one (null when the fallback is off or there is none), as chosen in
    /// Settings → "Check the order". Every model request of the user (the check, the letter, a board discussion) uses them.
    /// </summary>
    public static async Task<(ModelChoice Main, ModelChoice? Fallback)> ForUserAsync(JobAnalyzers analyzers, SmartCRM.Core.Entities.LeadSearchSettings s, CancellationToken ct)
    {
        var provider = analyzers.Find(s.AnalysisProvider) ?? analyzers.Default;
        var main = new ModelChoice(provider, s.AnalysisModel ?? provider.DefaultModel);
        if (!s.AnalysisUseFallback) return (main, null);
        if (s.AnalysisFallbackModel is { } model && analyzers.Find(s.AnalysisFallbackProvider ?? provider.Provider) is { } fallbackProvider)
            return (main, new ModelChoice(fallbackProvider, model));
        return (main, await AutomaticFallback(analyzers, main, ct));
    }

    /// <summary>
    /// The automatic fallback: a model of the same provider; if it has none (or has no key), the default model of
    /// another provider that is set up.
    /// </summary>
    public static async Task<ModelChoice?> AutomaticFallback(JobAnalyzers all, ModelChoice main, CancellationToken ct)
    {
        if (main.Analyzer.IsConfigured
            && DefaultFallback(main.Model, await main.Analyzer.ModelsAsync(ct), main.Analyzer.FallbackPreference) is { } same)
            return new ModelChoice(main.Analyzer, same);
        return all.All.FirstOrDefault(a => a != main.Analyzer && a.IsConfigured) is { } other
            ? new ModelChoice(other, other.DefaultModel)
            : null;
    }

    /// <summary>
    /// Asks <paramref name="main"/>, then once <paramref name="fallback"/> if the main one could not answer: a model of the
    /// same provider only when another model may help (not for a refused key), a model of another provider always.
    /// </summary>
    public static async Task<JobAnalysis> RunAsync(
        JobAnalysisInput input, ModelChoice main, ModelChoice? fallback, ILogger log, CancellationToken ct)
    {
        var (answer, by, from, reason) = await AskAsync(m => m.Analyzer.AnalyzeAsync(input, m.Model, ct), main, fallback, log, "Order check");
        return answer with { Provider = by.Analyzer.Provider, FallbackFrom = from, FallbackReason = reason };
    }

    /// <summary>
    /// The same order for any request (the check, the letter): <paramref name="main"/> first, then once the fallback.
    /// <c>FallbackFrom</c> names the main model when the fallback answered (with its provider when that is another one).
    /// </summary>
    public static async Task<(T Answer, ModelChoice By, string? FallbackFrom, string? FallbackReason)> AskAsync<T>(
        Func<ModelChoice, Task<T>> ask, ModelChoice main, ModelChoice? fallback, ILogger log, string task)
    {
        try
        {
            return (await ask(main), main, null, null);
        }
        catch (JobAnalysisException first) when (fallback is not null && fallback != main
            && (first.TryAnotherModel || fallback.Analyzer.Provider != main.Analyzer.Provider))
        {
            log.LogInformation("{Task}: {Main} did not answer, asking {Fallback}", task, main.ToString(), fallback.ToString());
            var sameProvider = fallback.Analyzer.Provider == main.Analyzer.Provider;
            try
            {
                return (await ask(fallback), fallback, sameProvider ? main.Model : main.ToString(), first.Message);
            }
            catch (JobAnalysisException second)
            {
                var (a, b) = sameProvider ? (main.Model, fallback.Model) : (main.ToString(), fallback.ToString());
                throw new JobAnalysisException($"{a}: {first.Message}; the fallback {b}: {second.Message}", second.TryAnotherModel, second, first.LimitReached || second.LimitReached);
            }
        }
    }
}
