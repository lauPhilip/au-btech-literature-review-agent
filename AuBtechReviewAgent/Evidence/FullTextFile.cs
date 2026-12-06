using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AuBtechReviewAgent;

// Where a paper's PDF is kept in the run folder (#587). The name is "fulltext-" and the first 20 hex digits of the
// SHA-256 of a key of the paper's own: its DOI (without resolver prefix, in lower case, since DOIs are case-insensitive),
// or its record id when it has no DOI. Two papers whose titles start alike no longer share a file, and the same paper
// gets the same name in every run, so a re-check after the run finds the copy the run used. What the file is (title, id,
// DOI, address) is written beside it in a small JSON record with the same prefix, which goes into the archive with it. A
// copy an older run saved under its title (DocumentRAGUtility.PdfFileName) is still read, never written.
public static class FullTextFile
{
    public const string Prefix = "fulltext-";

    public sealed record Record(string Title, string Id, string? Doi, string? Url, string Key);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string KeyOf(AcademicPaper paper) => KeyOf(paper.Id, paper.Doi);

    public static string KeyOf(string id, string? doi) => NormalDoi(doi) is { } d ? "doi:" + d : "id:" + id.Trim();

    public static string PdfName(AcademicPaper paper) => PdfName(paper.Id, paper.Doi);

    public static string PdfName(string id, string? doi) => Stem(KeyOf(id, doi)) + ".pdf";

    public static string RecordName(AcademicPaper paper) => RecordName(paper.Id, paper.Doi);

    public static string RecordName(string id, string? doi) => Stem(KeyOf(id, doi)) + ".json";

    public static bool IsRecordFile(string fileName) =>
        fileName.StartsWith(Prefix, StringComparison.Ordinal) && fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    public static void WriteRecord(string folder, AcademicPaper paper, string? url)
    {
        var record = new Record(paper.Title ?? "", paper.Id, NormalDoi(paper.Doi), url, KeyOf(paper));
        File.WriteAllText(Path.Join(folder, RecordName(paper)), JsonSerializer.Serialize(record, Json));
    }

    private static string Stem(string key)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Prefix + Convert.ToHexString(hash, 0, 10).ToLowerInvariant();
    }

    private static string? NormalDoi(string? doi)
    {
        if (string.IsNullOrWhiteSpace(doi)) return null;
        string d = doi.Trim();
        foreach (var prefix in new[] { "https://doi.org/", "http://doi.org/", "https://dx.doi.org/", "http://dx.doi.org/", "doi:" })
            if (d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) d = d[prefix.Length..];
        return d.Length == 0 ? null : d.ToLowerInvariant();
    }
}
