using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AuBtechReviewAgent;

/// <summary>Settings bound from the "Quota" section of appsettings.json / user secrets.</summary>
public class QuotaOptions
{
    /// <summary>Runs per client address per UTC day on the server's own Mistral key.</summary>
    public int FreeRunsPerDay { get; set; } = 3;

    /// <summary>
    /// Ceiling on server-key runs per UTC day across everyone. A per-address limit is easy to get around
    /// (VPN, phone hotspot); this is what actually caps the Mistral bill. 0 = no global ceiling.
    /// </summary>
    public int GlobalFreeRunsPerDay { get; set; } = 50;

    /// <summary>Runs per client address per hour when the user brings their own Mistral key. 0 = no limit.</summary>
    public int OwnKeyRunsPerHour { get; set; } = 10;

    /// <summary>Highest "max results per source" allowed on the free tier (the main cost driver).</summary>
    public int FreeTierMaxResults { get; set; } = 5;

    /// <summary>Developer access token. Keep it in user secrets / server environment, never in git.</summary>
    public string? AdminToken { get; set; }

    /// <summary>When true, every run is unlimited while ASPNETCORE_ENVIRONMENT is Development.</summary>
    public bool UnlimitedInDevelopment { get; set; } = true;

    /// <summary>Where the run counters are stored (relative paths are resolved against the content root).</summary>
    public string StoragePath { get; set; } = Path.Join("App_Data", "run-quota.json");
}

public enum QuotaTier { Free, OwnKey, Developer }

/// <summary>Whether a new run is allowed for this browser, how many are used and left, and what to tell the reviewer.</summary>
/// <param name="ResetsUtc">When the next run becomes available again, if the limit is reached (shown as "in 5 h 12 min").</param>
public record QuotaStatus(QuotaTier Tier, bool Allowed, int Used, int Limit, string Message, DateTime? ResetsUtc = null)
{
    public int Remaining => Math.Max(0, Limit - Used);
}

/// <summary>A reserved run. Hand it back with <see cref="RunQuotaService.Refund"/> if the run never started.</summary>
public record QuotaLease(string Bucket, DateTime ReservedAtUtc, bool CountsTowardsGlobal);

/// <summary>
/// Daily run quota per client address, replacing the ASP.NET rate-limiter policy that was defined but
/// never attached (and could not have worked anyway: in Blazor Server a button click travels over the
/// SignalR circuit, not as an HTTP request the middleware sees).
///
/// Counters are written to a small JSON file so a restart or redeploy does not reset everyone's quota. With a shared limit store
/// (issue #851, RunQuotaService.Counters.cs) every instance counts in the same place and the file keeps only the secret.
/// Client addresses are never stored: each is replaced by an HMAC with Limits:HmacSecret or else a random per-install secret, which
/// is enough to count runs but cannot be turned back into an IP address.
/// </summary>
public partial class RunQuotaService
{
    // Named by an HMAC like the address buckets, so the shared table holds no readable bucket names.
    private string GlobalFreeBucket => _globalFreeBucket ??= "global:" + Digest("global-free");
    private string? _globalFreeBucket;

    private readonly QuotaOptions _options;
    private readonly bool _isDevelopment;
    private readonly Func<DateTime> _utcNow;
    private readonly string _storagePath;
    private readonly object _gate = new();
    private readonly QuotaFile _data;
    private readonly byte[] _hmacKey;

    public RunQuotaService(QuotaOptions options, bool isDevelopment, string contentRoot, Func<DateTime>? utcNow = null, byte[]? hmacSecret = null, ILimitStore? shared = null)
    {
        _shared = shared;
        _options = options;
        _isDevelopment = isDevelopment;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _storagePath = Path.IsPathRooted(options.StoragePath) ? options.StoragePath : Path.Join(contentRoot, options.StoragePath);
        _data = Load();
        // Limits:HmacSecret (LimitSecret) when set, so every instance names an address's counter alike; else the install's own secret.
        _hmacKey = hmacSecret ?? Convert.FromBase64String(_data.Secret);
    }

    public QuotaOptions Options => _options;

    /// <summary>Developer token (or Development environment) beats own key, which beats the free tier.</summary>
    public QuotaTier ResolveTier(bool hasOwnMistralKey, string? adminToken)
    {
        if (_isDevelopment && _options.UnlimitedInDevelopment) return QuotaTier.Developer;
        if (IsValidAdminToken(adminToken)) return QuotaTier.Developer;
        return hasOwnMistralKey ? QuotaTier.OwnKey : QuotaTier.Free;
    }

    public bool IsValidAdminToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(_options.AdminToken) || string.IsNullOrWhiteSpace(token)) return false;
        // Compare fixed-length hashes in constant time so the check does not leak the token by timing.
        byte[] expected = SHA256.HashData(Encoding.UTF8.GetBytes(_options.AdminToken.Trim()));
        byte[] actual = SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim()));
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    /// <summary>Largest "max results per source" this tier may use.</summary>
    public int MaxResultsFor(QuotaTier tier, int requested)
    {
        int clamped = Math.Clamp(requested, 1, 50);
        return tier == QuotaTier.Free ? Math.Min(clamped, Math.Max(1, _options.FreeTierMaxResults)) : clamped;
    }

    public QuotaStatus GetStatus(string clientAddress, QuotaTier tier)
    {
        lock (_gate)
        {
            return Evaluate(clientAddress, tier);
        }
    }

    /// <summary>Checks the quota and, if a run is allowed, counts it straight away (so a double click cannot start two runs on one slot).</summary>
    public bool TryReserve(string clientAddress, QuotaTier tier, out QuotaStatus status, out QuotaLease? lease)
    {
        lock (_gate)
        {
            status = Evaluate(clientAddress, tier);
            lease = null;
            if (!status.Allowed) return false;
            if (tier == QuotaTier.Developer) return true; // not counted

            DateTime now = _utcNow();
            string bucket = BucketFor(clientAddress, tier);
            bool global = tier == QuotaTier.Free;
            // The look above only decides the message. The place itself is taken with TryAdd, which checks the limit and adds in one
            // step, so two instances that start together cannot both take the last place (issue: quota overshoot).
            DateTime since = global ? now.Date.AddTicks(-1) : now.AddHours(-1);
            int limit = global ? Math.Max(0, _options.FreeRunsPerDay) : _options.OwnKeyRunsPerHour > 0 ? _options.OwnKeyRunsPerHour : int.MaxValue;
            bool taken = TryAddEvent(bucket, now, since, limit);
            if (taken && global)
            {
                int globalLimit = _options.GlobalFreeRunsPerDay > 0 ? _options.GlobalFreeRunsPerDay : int.MaxValue;
                if (!TryAddEvent(GlobalFreeBucket, now, since, globalLimit)) { Remove(bucket, now); taken = false; }
            }
            if (!taken)
            {
                status = Evaluate(clientAddress, tier);
                if (status.Allowed) status = status with { Allowed = false }; // the last place went to a start on another instance
                return false;
            }
            Save();

            lease = new QuotaLease(bucket, now, global);
            status = Evaluate(clientAddress, tier);
            return true;
        }
    }

    /// <summary>Gives a reserved run back, e.g. when the run failed before doing any work.</summary>
    public void Refund(QuotaLease lease)
    {
        lock (_gate)
        {
            Remove(lease.Bucket, lease.ReservedAtUtc);
            if (lease.CountsTowardsGlobal) Remove(GlobalFreeBucket, lease.ReservedAtUtc);
            Save();
        }
    }

    /// <summary>
    /// Normalises the address used as the quota key. IPv4-mapped IPv6 becomes plain IPv4, and IPv6 is cut
    /// to its /64 prefix because one household or phone typically gets a whole /64 and can rotate within it.
    /// </summary>
    public static string NormalizeClientAddress(IPAddress? address)
    {
        if (address == null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte[] bytes = address.GetAddressBytes();
            for (int i = 8; i < 16; i++) bytes[i] = 0;
            return new IPAddress(bytes) + "/64";
        }
        return address.ToString();
    }

    // ── internals ──────────────────────────────────────────────────────────────────────────────

    private QuotaStatus Evaluate(string clientAddress, QuotaTier tier)
    {
        DateTime now = _utcNow();
        switch (tier)
        {
            case QuotaTier.Developer:
                return new QuotaStatus(tier, true, 0, int.MaxValue, "Developer access: no run limit.");

            case QuotaTier.OwnKey:
            {
                int limit = _options.OwnKeyRunsPerHour;
                if (limit <= 0) return new QuotaStatus(tier, true, 0, int.MaxValue, "Own Mistral key: no run limit.");
                int used = Count(BucketFor(clientAddress, tier), now.AddHours(-1));
                if (used < limit) return new QuotaStatus(tier, true, used, limit, $"Own Mistral key: {limit - used} of {limit} runs left this hour.");
                // The oldest run in the last hour drops out of the window first.
                DateTime frees = Oldest(BucketFor(clientAddress, tier), now.AddHours(-1)).AddHours(1);
                return new QuotaStatus(tier, false, used, limit,
                    $"Own Mistral key: all {limit} runs for this hour are used. The next one is available {ResetText(frees - now)}.", frees);
            }

            default:
            {
                int limit = Math.Max(0, _options.FreeRunsPerDay);
                int used = Count(BucketFor(clientAddress, tier), now.Date.AddTicks(-1));
                int globalUsed = Count(GlobalFreeBucket, now.Date.AddTicks(-1));

                DateTime midnight = now.Date.AddDays(1);
                if (used >= limit)
                    return new QuotaStatus(tier, false, used, limit,
                        $"Free tier: you have used all {limit} runs for today. New runs are available {ResetText(midnight - now)} (midnight UTC), or right away with your own Mistral key.", midnight);
                if (_options.GlobalFreeRunsPerDay > 0 && globalUsed >= _options.GlobalFreeRunsPerDay)
                    return new QuotaStatus(tier, false, used, limit,
                        $"Free tier: today's shared free runs are used up by all visitors together. New runs are available {ResetText(midnight - now)} (midnight UTC), or right away with your own Mistral key.", midnight);
                return new QuotaStatus(tier, true, used, limit, $"Free tier: {limit - used} of {limit} runs left today.");
            }
        }
    }

    private string BucketFor(string clientAddress, QuotaTier tier)
    {
        return $"{(tier == QuotaTier.OwnKey ? "own" : "free")}:{Digest(clientAddress ?? "unknown")}";
    }

    private string Digest(string text)
    {
        using var hmac = new HMACSHA256(_hmacKey);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(text)))[..24];
    }

    /// <summary>"in 5 h 12 min", "in 12 min" or "in less than a minute", rounded up so it is never too early.</summary>
    public static string ResetText(TimeSpan wait)
    {
        int minutes = (int)Math.Ceiling(Math.Max(0, wait.TotalMinutes));
        if (minutes <= 0) return "in less than a minute";
        return minutes < 60 ? $"in {minutes} min" : $"in {minutes / 60} h{(minutes % 60 == 0 ? "" : $" {minutes % 60} min")}";
    }
}
