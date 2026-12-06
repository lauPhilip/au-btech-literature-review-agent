using System;
using System.Security.Cryptography;
using System.Text;

namespace AuBtechReviewAgent;

// Turns a caller's key or address into a short HMAC, so the rate limiter can count calls per key and per address without
// holding either. The secret is Limits:HmacSecret when it is set, so all instances count alike and a restart keeps the
// fingerprints; otherwise it is random and lives only in memory, and no fingerprint can be matched to a key or an
// address outside this process. This is the same idea as RunQuotaService, which counts client addresses by their HMAC:
// OfAddress is the digest it names its counters with. A fingerprint is 24 hex digits of HMAC-SHA256, or "none" without a key.
public sealed class ApiKeyFingerprint(byte[]? secret = null)
{
    private readonly byte[] _secret = LimitSecret.OrRandom(secret);

    public string Of(string? key)
    {
        if (string.IsNullOrEmpty(key)) return "none";
        return Convert.ToHexString(HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(key)))[..24];
    }

    public string OfAddress(string address) => Convert.ToHexString(HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(address)))[..24];
}
