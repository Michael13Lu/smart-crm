namespace SmartCRM.Core.Entities;

/// <summary>
/// Where a note came from: typed in the CRM, sent to the Telegram bot as text or as a voice message,
/// or added by an AI assistant through the MCP server.
/// </summary>
public enum NoteSource { Web, Telegram, TelegramVoice, Assistant }

/// <summary>
/// A voice note's transcription. None = not a voice note. Pending = waiting for the speech model;
/// Failed = gave up after a few tries (the voice can still be retried: Telegram keeps the file).
/// </summary>
public enum NoteVoiceState { None, Pending, Done, Failed }

/// <summary>
/// A quick thought: typed in the CRM or sent to the bot from the phone. It waits in the Inbox until it is filed
/// under a business or a topic, or archived. Private to its owner: nobody else sees it, admins included.
/// </summary>
public class Note
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    /// <summary>What was written, or the transcript of the voice (editable). Empty while a voice note waits.</summary>
    public string Text { get; set; } = string.Empty;
    public NoteSource Source { get; set; } = NoteSource.Web;

    /// <summary>Telegram's id of the voice file. Only the id is kept: the audio itself is downloaded again when needed.</summary>
    public string? VoiceFileId { get; set; }
    public int? VoiceSeconds { get; set; }
    public NoteVoiceState VoiceState { get; set; } = NoteVoiceState.None;
    public int VoiceAttempts { get; set; }
    /// <summary>Why the last transcription failed, in words for the user (never a key or a URL).</summary>
    public string? VoiceError { get; set; }
    /// <summary>The Telegram chat to send the transcript back to.</summary>
    public long? TelegramChatId { get; set; }

    /// <summary>Filed under a business (Prospects).</summary>
    public Guid? ProspectId { get; set; }
    public Prospect? Prospect { get; set; }
    /// <summary>Filed under a topic of the user's own, e.g. "Dental clinics" or "Learning".</summary>
    public string? Topic { get; set; }

    /// <summary>Dealt with: out of the Inbox and of the lists, kept for later.</summary>
    public bool IsArchived { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Still to be sorted: not filed under a business or a topic and not archived.</summary>
    public bool InInbox => !IsArchived && ProspectId is null && Topic is null;
}
