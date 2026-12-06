using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The extraction of a multivocal run (multivocal-extraction.json, in the run archive): for each source and each
// attribute of the fixed map, the values with the quote from the page that shows each. Only the values whose quote was
// found in the page are supported; the values whose quote was not found, those of an open attribute that name one of
// the review's own included sources, and those of an attribute about tools that are not a tool (ToolNameRules.NotATool)
// are kept on file and never used or counted. An attribute with no supported value is not stated. Each source also has
// the facts code records (MultivocalMapper.KnownFacts), its purpose (G12) with its quote (null when the quote was not
// in the page), the research questions it informs, decided in code, and for a formal source (block I-5) its text basis,
// "full text" or "abstract only" (decision 8). When the model was not given the whole kept text, it says what it was
// given (FormalExtractionText, GreyPageText.ForExtraction), e.g. "14 of 83 passages of the full text (8,104 of 41,230
// characters)".
//
// The file holds the map version every source was extracted against; the open-attribute names merged in code
// (OpenNameMerger; empty for runs made before #249); the values left out because they name one of the review's own
// sources; the rules that split, matched and left out open values (ToolNameRules.Version; null for runs made before
// #466), with the values split into several names and the tool values not counted, each with why (#466). How many
// sources have each value of an attribute gives the systematic map's counts (G12) for questions about frequency.
public sealed class ExtractedValue
{
    public string Value { get; set; } = "";
    public string Quote { get; set; } = "";
}

public sealed class ExtractedAttribute
{
    public string Attribute { get; set; } = "";

    public List<ExtractedValue> Values { get; set; } = new();

    public List<ExtractedValue> Unsupported { get; set; } = new();

    public List<ExtractedValue> OwnSource { get; set; } = new();

    public List<ExtractedValue> NotATool { get; set; } = new();

    public bool NotStated => Values.Count == 0;
}

public sealed class GreyExtraction
{
    public string Address { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string TextSha256 { get; set; } = "";

    public List<KnownFact> Known { get; set; } = new();

    public ExtractedValue? Purpose { get; set; }

    public List<string> Coverage { get; set; } = new();
    public List<ExtractedAttribute> Attributes { get; set; } = new();
    public string? Error { get; set; }
    public bool FromCache { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Formal { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? TextBasis { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Passages { get; set; }
}

public sealed class KnownFact
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class MultivocalExtractionFile
{
    public Guid RunId { get; set; }
    public DateTime ExtractedUtc { get; set; }
    public string PromptVersion { get; set; } = "";
    public string Model { get; set; } = "";

    public int MapVersion { get; set; }
    public List<GreyExtraction> Sources { get; set; } = new();

    public List<NameMerge> NameMerges { get; set; } = new();

    public List<OwnSourceValue> OwnSourceValues { get; set; } = new();

    public string? NameRules { get; set; }

    public List<SplitValue> SplitValues { get; set; } = new();

    public List<NotToolValue> NotToolValues { get; set; } = new();

    public IReadOnlyList<(string Value, int Sources)> Counts(string attribute)
    {
        var extracted = Sources.Where(s => s.Error == null).Select(s => s.Attributes.FirstOrDefault(a => a.Attribute == attribute)).ToList();
        var counts = extracted.Where(a => a != null).SelectMany(a => a!.Values.Select(v => v.Value).Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Value: g.Key, Sources: g.Count()))
            .OrderByDescending(x => x.Sources).ThenBy(x => x.Value)
            .ToList();
        int notStated = extracted.Count(a => a == null || a.NotStated);
        if (notStated > 0) counts.Add(("not stated", notStated));
        return counts;
    }
}

public sealed class NameMerge
{
    public string Attribute { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Merged { get; set; } = new();
}

public sealed class OwnSourceValue
{
    public string Attribute { get; set; } = "";
    public string Value { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class SplitValue
{
    public string Attribute { get; set; } = "";
    public string Value { get; set; } = "";
    public List<string> Parts { get; set; } = new();
}

public sealed class NotToolValue
{
    public string Attribute { get; set; } = "";
    public string Value { get; set; } = "";
    public string Reason { get; set; } = "";
}
