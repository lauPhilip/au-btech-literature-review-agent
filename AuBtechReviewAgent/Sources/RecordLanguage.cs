using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The language of a record as its source's metadata names it (step R4 of the rapid review, decision 0021, issue #1429).
// OpenAlex and Crossref give an ISO 639-1 code ("en"); a few records give a three-letter code or a name. Code turns each
// into the lower-case two-letter code, and leaves out what it cannot read, so a record never gets a language its source
// did not give. Only a rapid run acts on it: a record whose language is known and is not English is removed before
// screening; a record with none is kept, because a missing field says nothing about the text.
public static class RecordLanguage
{
    public const string English = "en";

    private static readonly Dictionary<string, string> Longer = new(StringComparer.OrdinalIgnoreCase)
    {
        ["eng"] = "en", ["english"] = "en", ["ger"] = "de", ["deu"] = "de", ["german"] = "de", ["fre"] = "fr", ["fra"] = "fr",
        ["french"] = "fr", ["spa"] = "es", ["spanish"] = "es", ["por"] = "pt", ["portuguese"] = "pt", ["chi"] = "zh", ["zho"] = "zh",
        ["chinese"] = "zh", ["jpn"] = "ja", ["japanese"] = "ja", ["rus"] = "ru", ["russian"] = "ru", ["ita"] = "it", ["italian"] = "it",
        ["dan"] = "da", ["danish"] = "da", ["dut"] = "nl", ["nld"] = "nl", ["dutch"] = "nl", ["kor"] = "ko", ["korean"] = "ko",
    };

    public static string? Normalize(string? value)
    {
        string v = (value ?? "").Trim();
        int dash = v.IndexOfAny(new[] { '-', '_' });
        if (dash == 2) v = v[..2];
        if (v.Length == 2 && char.IsAsciiLetter(v[0]) && char.IsAsciiLetter(v[1])) return v.ToLowerInvariant();
        return Longer.TryGetValue(v, out var code) ? code : null;
    }

    public static bool IsOther(string? language) => Normalize(language) is { } code && code != English;
}
