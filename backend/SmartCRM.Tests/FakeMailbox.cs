using SmartCRM.API.Services;

namespace SmartCRM.Tests;

/// <summary>A mailbox in memory instead of Gmail: emails after the last one read, or a refusal.</summary>
public sealed class FakeMailbox : IMailboxReader
{
    public const long Validity = 777;
    public List<MailItem> Emails { get; } = [];
    /// <summary>The password the "server" accepts.</summary>
    public string Password { get; set; } = "abcdefghijklmnop";
    public List<(string Address, string Password, long? AfterUid)> Calls { get; } = [];

    public Task<MailFetch> FetchAsync(string address, string password, long? afterUid, long? uidValidity, DateTime sinceUtc,
        CancellationToken ct = default)
    {
        Calls.Add((address, password, afterUid));
        if (password != Password) throw new MailboxException("the mailbox did not accept the address and app password");
        var after = uidValidity == Validity ? afterUid : null;
        var items = Emails.Where(e => after is null ? e.Date >= sinceUtc.Date.AddDays(-1) : e.Uid > after)
            .Where(e => JobMailParser.SourceOf(e.From) is not null).ToList();
        long? last = Emails.Count > 0 ? Emails.Max(e => e.Uid) : after;
        return Task.FromResult(new MailFetch(Validity, last, items));
    }

    public Task<IReadOnlyList<MailItem>> FetchFromAsync(string address, string password, IReadOnlyList<string> domains, DateTime sinceUtc, CancellationToken ct = default) =>
        password != Password ? throw new MailboxException("the mailbox did not accept the address and app password")
            : Task.FromResult<IReadOnlyList<MailItem>>(Emails.Where(e => e.Date >= sinceUtc && domains.Any(d => e.From.EndsWith(d))).ToList());
}
