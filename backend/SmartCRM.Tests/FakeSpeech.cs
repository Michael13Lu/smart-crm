using System.Collections.Concurrent;
using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>Answers with a set transcript, or fails as Groq would, and records the files it got.</summary>
public sealed class FakeSpeech : ISpeechToText
{
    public bool IsConfigured { get; set; } = true;
    public string NotConfiguredReason => "voice notes are not set up: add GROQ_API_KEY in the hosting settings";
    /// <summary>The transcript per audio content (the bytes as text); missing = "hello".</summary>
    public ConcurrentDictionary<string, string> Transcripts { get; } = new();
    /// <summary>Set to make the next calls fail.</summary>
    public SpeechException? Failure { get; set; }
    public ConcurrentQueue<string> FileNames { get; } = new();

    public Task<string> TranscribeAsync(byte[] audio, string fileName, CancellationToken ct = default)
    {
        FileNames.Enqueue(fileName);
        if (Failure is not null) throw Failure;
        var key = System.Text.Encoding.UTF8.GetString(audio);
        return Task.FromResult(Transcripts.TryGetValue(key, out var t) ? t : "hello");
    }
}
