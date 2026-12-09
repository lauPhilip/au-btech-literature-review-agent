using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// living-chain.json, in the folder and the archive of every living review version after the first (decision 0029,
// step L3): every earlier version, oldest first, with its run id, its version number, when it started, and the SHA-256
// its archive's manifest gives itself. The next update checks its parent against this list before it reads anything,
// so a version that was edited breaks the chain where anyone can see it (PRISMA-LSR item L4 lists the versions). The
// file is read as data: an entry whose run id is empty, whose version is not a number such as 3 or 2.1, or whose hash
// is not 64 hexadecimal characters makes the whole file unreadable, and Parse gives null.
public sealed record LivingLink(Guid RunId, string Version, DateTime StartedUtc, string ManifestSha256);

public sealed partial record LivingChain(IReadOnlyList<LivingLink> Versions)
{
    public const string FileName = "living-chain.json";

    public static readonly LivingChain Empty = new(Array.Empty<LivingLink>());

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    [GeneratedRegex(@"^\d{1,4}(\.\d{1,4})?$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionNumber();

    public LivingChain Then(LivingLink parent) => new(Versions.Append(parent).ToList());

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static LivingChain? Parse(string json)
    {
        try
        {
            var chain = JsonSerializer.Deserialize<LivingChain>(json, Json);
            if (chain?.Versions == null) return null;
            return chain.Versions.All(Valid) ? chain : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static LivingChain? Read(string runFolder)
    {
        string path = Path.Join(runFolder, FileName);
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
    }

    public static bool Valid(LivingLink? link) =>
        link != null && link.RunId != Guid.Empty && VersionNumber().IsMatch(link.Version ?? "") && LivingVersionStore.IsSha256(link.ManifestSha256);
}
