using System;
using System.IO;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The list of living review versions this site made (decision 0029, step L3): one empty file per archive, named by the
// SHA-256 that its manifest gives itself (ManifestSha256), in a folder per run under App_Data/living. An archive's
// manifest is hashed but not signed, so someone who edits a file and recomputes every hash passes the archive check;
// an update therefore accepts a parent only when this site wrote that manifest. Each download of a living run's
// archive is listed, since its notes or edits may have changed since the last one. Nothing else is kept: no review
// content, no key, no address. The list outlives the 7-day run folders, for as long as the review is living. None is
// the store that lists nothing, for tests and for a server without the folder.
public sealed partial class LivingVersionStore(string? root)
{
    public static readonly LivingVersionStore None = new(null);

    public string? Root { get; } = string.IsNullOrWhiteSpace(root) ? null : Path.GetFullPath(root);

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Hex();

    public bool Register(Guid runId, string? manifestSha256)
    {
        if (Root == null || runId == Guid.Empty || !IsSha256(manifestSha256)) return false;
        string folder = Path.Join(Root, runId.ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Join(folder, manifestSha256);
        if (!File.Exists(path)) File.WriteAllBytes(path, Array.Empty<byte>());
        return true;
    }

    public bool Knows(Guid runId, string? manifestSha256) =>
        Root != null && runId != Guid.Empty && IsSha256(manifestSha256) && File.Exists(Path.Join(Root, runId.ToString("N"), manifestSha256));

    public static bool IsSha256(string? value) => value != null && Sha256Hex().IsMatch(value);
}
