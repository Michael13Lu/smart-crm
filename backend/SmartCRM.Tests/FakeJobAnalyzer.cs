using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>A provider's language model in memory instead of Groq or Gemini: records what it was given and answers as told.</summary>
public sealed class FakeJobAnalyzer : IJobAnalyzer
{
    public string Provider { get; init; } = GroqJobAnalyzer.Id;
    public string Name { get; init; } = "Groq";
    public string KeyVariable { get; init; } = GroqJobAnalyzer.Key;
    public bool IsConfigured { get; set; } = true;
    public string DefaultModel { get; init; } = GroqJobAnalyzer.BuiltIn;
    public IReadOnlyList<string> FallbackPreference { get; init; } = GroqJobAnalyzer.Preference;
    /// <summary>What the provider's model list returns.</summary>
    public List<string> Models { get; set; } = ["llama-3.1-8b-instant", "openai/gpt-oss-120b", "openai/gpt-oss-20b", "qwen/qwen3-32b"];
    public List<JobAnalysisInput> Calls { get; } = [];
    /// <summary>The model of each call, in order.</summary>
    public List<string> AskedModels { get; } = [];
    /// <summary>Thrown by every model instead of answering, when set (and no other model of this provider may answer).</summary>
    public string? Failure { get; set; }
    /// <summary>These models answer "limit used up" (another model may answer).</summary>
    public HashSet<string> OutOfLimit { get; } = [];

    /// <summary>A second provider, set up, with its own models.</summary>
    public static FakeJobAnalyzer ForGemini() => new()
    {
        Provider = GeminiJobAnalyzer.Id, Name = "Gemini", KeyVariable = GeminiJobAnalyzer.Key,
        DefaultModel = GeminiJobAnalyzer.BuiltIn, FallbackPreference = GeminiJobAnalyzer.Preference,
        Models = [GeminiJobAnalyzer.BuiltIn, "gemini-3.6-flash"],
    };

    public Task<IReadOnlyList<string>> ModelsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(IsConfigured ? Models : []);

    /// <summary>What each letter request was given, in order.</summary>
    public List<ClientLetterInput> Letters { get; } = [];

    /// <summary>What each conversation was given (the instructions and the turns), in order.</summary>
    public List<(string System, IReadOnlyList<ChatTurn> Turns)> Chats { get; } = [];

    /// <summary>When set, the conversation answers this instead of the usual echo.</summary>
    public string? ChatReply { get; set; }

    /// <summary>What it answers to a question for a JSON object.</summary>
    public Func<string, string> Json { get; set; } = _ => "{}";
    public List<(string System, string User)> JsonAsked { get; } = [];

    public Task<string> AskJsonAsync(string system, string user, string model, CancellationToken ct = default)
    {
        lock (JsonAsked) JsonAsked.Add((system, user));
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        if (Failure is { } f) throw new JobAnalysisException(f, tryAnotherModel: false);
        if (OutOfLimit.Contains(model)) throw new JobAnalysisException($"{Name}'s free limit is used up for now", limitReached: true);
        return Task.FromResult(Json(user));
    }

    public Task<string> ChatAsync(string system, IReadOnlyList<ChatTurn> turns, string model, CancellationToken ct = default)
    {
        Chats.Add((system, turns));
        AskedModels.Add(model);
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        if (Failure is { } f) throw new JobAnalysisException(f, tryAnotherModel: false);
        if (OutOfLimit.Contains(model)) throw new JobAnalysisException($"{Name}'s free limit is used up for now");
        return Task.FromResult(ChatReply ?? $"{Name} {model}: what does the owner say about “{turns[^1].Text}”?");
    }

    public Task<string> WriteLetterAsync(ClientLetterInput input, string model, CancellationToken ct = default)
    {
        Letters.Add(input);
        AskedModels.Add(model);
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        if (Failure is { } f) throw new JobAnalysisException(f, tryAnotherModel: false);
        if (OutOfLimit.Contains(model)) throw new JobAnalysisException($"{Name}'s free limit is used up for now");
        var questions = string.Join("\n", input.Questions.Select((q, n) => $"{n + 1}. {q}"));
        return Task.FromResult($"Hi,\n\nYou need {input.Title}.\n\nA few questions:\n{questions}\n\n{input.SenderName}");
    }

    public Task<JobAnalysis> AnalyzeAsync(JobAnalysisInput input, string model, CancellationToken ct = default)
    {
        Calls.Add(input);
        AskedModels.Add(model);
        if (!IsConfigured) throw new JobAnalysisException($"the server has no {KeyVariable}: {Name} is not set up", tryAnotherModel: false);
        if (Failure is { } f) throw new JobAnalysisException(f, tryAnotherModel: false);
        if (OutOfLimit.Contains(model)) throw new JobAnalysisException($"{Name}'s free limit is used up for now");
        var full = !string.IsNullOrEmpty(input.FullText);
        return Task.FromResult(new JobAnalysis(
            full ? "skip" : "careful", full ? 5 : 50, full ? 90 : 50,
            full ? "Объём SaaS за €100: цена занижена в 20–50 раз." : "Известно только начало текста.",
            "$3,000–5,000, 1–2 месяца", ["календарь выплат", "платные тарифы"], ["торга не будет"],
            full ? ["начать заявку со слова ORANGE"] : [], "Предложить только первый этап.", model,
            Language: input.Language));
    }
}
