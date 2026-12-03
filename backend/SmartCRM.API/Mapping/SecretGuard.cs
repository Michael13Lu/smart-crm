using System.Text.RegularExpressions;

namespace SmartCRM.API.Mapping;

/// <summary>
/// Keeps secrets out of the CRM: resources may say WHERE a secret is stored,
/// never contain the secret itself (no passwords, tokens or keys in fields or URLs).
/// </summary>
public static partial class SecretGuard
{
    private const string Message =
        "Do not store secrets here. Write only where the secret is kept (e.g. \"Bitwarden → Client X → Staging\").";

    // key=value / key: value with a sensitive key name
    [GeneratedRegex(@"(?i)\b(pass(word|wd)?|pwd|secret|token|api[-_ ]?key|access[-_ ]?key|private[-_ ]?key|client[-_ ]?secret|bearer)\b\s*[:=]\s*(?<value>\S+)")]
    private static partial Regex KeyValue();

    /// <summary>
    /// "Password: Bitwarden" says where the secret is — allowed.
    /// "password=Qw3rty!9" is the secret — blocked. Best effort: a value counts as
    /// secret-like when it mixes letters, digits and symbols, or is a long letter+digit string.
    /// ("1Password" or "Bitwarden/ClientX" stay allowed.)
    /// </summary>
    private static bool LooksLikeSecretValue(string value)
    {
        if (value.Length < 6) return false;
        var letters = value.Any(char.IsLetter);
        var digits = value.Any(char.IsDigit);
        var symbols = value.Any(c => !char.IsLetterOrDigit(c) && c is not ('/' or '-' or '>' or '→' or '.' or ','));
        return (letters && digits && symbols)
            || (digits && symbols)
            || (letters && digits && value.Length >= 12);
    }

    // Well-known token formats: GitHub, Slack, AWS access keys, JWTs, PEM private keys, OpenAI/Anthropic-style keys
    [GeneratedRegex(@"(gh[pousr]_[A-Za-z0-9]{20,}|xox[baprs]-[A-Za-z0-9-]{10,}|AKIA[0-9A-Z]{16}|eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.|-----BEGIN [A-Z ]*PRIVATE KEY-----|sk-[A-Za-z0-9_-]{20,})")]
    private static partial Regex KnownToken();

    // Sensitive query parameters in links
    [GeneratedRegex(@"(?i)^(token|access_token|auth|key|api_key|apikey|secret|password|pwd|sig|signature|code)$")]
    private static partial Regex SensitiveParam();

    /// <summary>Returns an error message when any value looks like it contains a secret, otherwise null.</summary>
    public static string? Check(params string?[] values)
    {
        foreach (var v in values)
        {
            if (string.IsNullOrWhiteSpace(v)) continue;
            if (KnownToken().IsMatch(v)) return Message;
            if (KeyValue().Matches(v).Any(m => LooksLikeSecretValue(m.Groups["value"].Value))) return Message;

            if (Uri.TryCreate(v.Trim(), UriKind.Absolute, out var uri) && uri.Scheme.StartsWith("http"))
            {
                if (!string.IsNullOrEmpty(uri.UserInfo)) return Message;
                var query = uri.Query.TrimStart('?');
                if (query.Length > 0 && query.Split('&')
                        .Select(part => Uri.UnescapeDataString(part.Split('=')[0]))
                        .Any(name => SensitiveParam().IsMatch(name)))
                    return Message;
            }
        }
        return null;
    }
}
