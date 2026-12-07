using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>A language model in memory instead of Groq: records what it was given and answers as told.</summary>
public sealed class FakeJobAnalyzer : IJobAnalyzer
{
    public bool IsConfigured { get; set; } = true;
    public string DefaultModel => "openai/gpt-oss-120b";
    /// <summary>What Groq's model list returns.</summary>
    public List<string> Models { get; set; } = ["llama-3.1-8b-instant", "openai/gpt-oss-120b", "openai/gpt-oss-20b", "qwen/qwen3-32b"];
    public List<JobAnalysisInput> Calls { get; } = [];
    /// <summary>The model of each call, in order.</summary>
    public List<string> AskedModels { get; } = [];
    /// <summary>Thrown by every model instead of answering, when set (and no other model may answer).</summary>
    public string? Failure { get; set; }
    /// <summary>These models answer "limit used up" (another model may answer).</summary>
    public HashSet<string> OutOfLimit { get; } = [];

    public Task<IReadOnlyList<string>> ModelsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(IsConfigured ? Models : []);

    public Task<JobAnalysis> AnalyzeAsync(JobAnalysisInput input, string model, CancellationToken ct = default)
    {
        Calls.Add(input);
        AskedModels.Add(model);
        if (Failure is { } f) throw new JobAnalysisException(f, tryAnotherModel: false);
        if (OutOfLimit.Contains(model)) throw new JobAnalysisException("Groq's free limit is used up for now");
        var full = !string.IsNullOrEmpty(input.FullText);
        return Task.FromResult(new JobAnalysis(
            full ? "skip" : "careful", full ? 5 : 50, full ? 90 : 50,
            full ? "Объём SaaS за €100: цена занижена в 20–50 раз." : "Известно только начало текста.",
            "$3,000–5,000, 1–2 месяца", ["календарь выплат", "платные тарифы"], ["торга не будет"],
            full ? ["начать заявку со слова ORANGE"] : [], "Предложить только первый этап.", model));
    }
}
