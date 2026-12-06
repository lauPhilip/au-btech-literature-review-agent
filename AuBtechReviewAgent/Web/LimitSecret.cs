using Microsoft.Extensions.Configuration;
using System;
using System.Security.Cryptography;

namespace AuBtechReviewAgent;

// The secret behind every limit counter's HMAC (Limits:HmacSecret, base64, at least 32 bytes). With one secret on every
// instance, a key or an address gets the same counter name everywhere, and a restart keeps the names. Without it each
// instance uses a random secret of its own that lives only in that process, as before. A value that is not base64, or
// shorter than 32 bytes, stops the start. The secret is never logged or put into a message.
public static class LimitSecret
{
    public const int MinBytes = 32;
    public const string Setting = "Limits:HmacSecret";

    public static byte[]? FromConfiguration(IConfiguration configuration) => Parse(configuration[Setting]);

    public static byte[]? Parse(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64)) return null;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(base64.Trim()); }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{Setting} must be base64 text of at least {MinBytes} random bytes. Make one with: openssl rand -base64 48");
        }
        if (bytes.Length < MinBytes)
            throw new InvalidOperationException($"{Setting} is too short: it must be at least {MinBytes} bytes once decoded. Make one with: openssl rand -base64 48");
        return bytes;
    }

    public static byte[] OrRandom(byte[]? configured) => configured ?? RandomNumberGenerator.GetBytes(MinBytes);
}
