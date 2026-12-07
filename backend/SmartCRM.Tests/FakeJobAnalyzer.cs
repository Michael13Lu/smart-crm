using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>A language model in memory instead of Groq: records what it was given and answers as told.</summary>
public sealed class FakeJobAnalyzer : IJobAnalyzer
{
    public bool IsConfigured { get; set; } = true;
    public List<JobAnalysisInput> Calls { get; } = [];
    /// <summary>Thrown instead of answering, when set.</summary>
    public string? Failure { get; set; }

    public Task<JobAnalysis> AnalyzeAsync(JobAnalysisInput input, CancellationToken ct = default)
    {
        Calls.Add(input);
        if (Failure is { } f) throw new JobAnalysisException(f);
        var full = !string.IsNullOrEmpty(input.FullText);
        return Task.FromResult(new JobAnalysis(
            full ? "skip" : "careful", full ? 5 : 50, full ? 90 : 50,
            full ? "Объём SaaS за €100: цена занижена в 20–50 раз." : "Известно только начало текста.",
            "$3,000–5,000, 1–2 месяца", ["календарь выплат", "платные тарифы"], ["торга не будет"],
            full ? ["начать заявку со слова ORANGE"] : [], "Предложить только первый этап.", "fake"));
    }
}
