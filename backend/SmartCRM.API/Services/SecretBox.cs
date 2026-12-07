using System.Security.Cryptography;
using System.Text;

namespace SmartCRM.API.Services;

/// <summary>
/// Encrypts the users' mailbox app passwords before they are stored (AES-256-GCM).
/// The key is MAIL_SECRET_KEY — 32 random bytes in base64 — kept only in the server's environment
/// (Render), never in the database or the repository. Without it mailboxes cannot be connected.
/// A new key makes the stored passwords unreadable: each user then enters theirs again.
/// </summary>
public sealed class SecretBox
{
    public const string KeyVariable = "MAIL_SECRET_KEY";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[]? _key;

    public SecretBox(IConfiguration config)
    {
        var text = config[KeyVariable];
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            var key = Convert.FromBase64String(text.Trim());
            if (key.Length == 32) _key = key;
        }
        catch (FormatException) { }
    }

    /// <summary>The key is set and valid.</summary>
    public bool IsConfigured => _key is not null;

    public string Encrypt(string plain)
    {
        var key = _key ?? throw new InvalidOperationException($"{KeyVariable} is not set.");
        var data = Encoding.UTF8.GetBytes(plain);
        var output = new byte[NonceSize + TagSize + data.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, data, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        return Convert.ToBase64String(output);
    }

    /// <summary>Null when the key is missing or is not the one the text was encrypted with.</summary>
    public string? Decrypt(string cipher)
    {
        if (_key is null) return null;
        try
        {
            var input = Convert.FromBase64String(cipher);
            if (input.Length < NonceSize + TagSize) return null;
            var plain = new byte[input.Length - NonceSize - TagSize];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize + TagSize), input.AsSpan(NonceSize, TagSize), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }
}
