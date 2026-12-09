using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The screening of a multivocal run (multivocal-screening.json, in the run archive). Each found source is linked to the
// ledger by its address key (MultivocalSearcher.AddressKey) and has a decision: "Included", "Excluded", "Duplicate"
// (the same title and producer found under another address, with the address that was screened) or "Error". A source is
// flagged for the reviewer when the two screenings disagreed, the confidence is low or the text looked like
// instructions, and it waits for the reviewer until it is looked at. Its second, independent screening is null when it
// was screened once; the reason for it is "included", "uncertain" or "flagged", or null when only the audit sample (or
// nothing) asked for it, and the source says whether it is in its pool's random audit sample, the only sources Cohen's
// kappa is computed over. When the reviewer confirms or changes a decision, the decision is theirs and the model's is
// kept. A formal source (an academic database's record) is marked; the mark is left out of a grey source's entry.
// Temperature is the temperature the screenings ran at, in the method's words, when it was not 0: a model that takes
// none ran at its default (#1376). Null, and left out of the file, means temperature 0, as in every run before.
//
// The file names the model of the second screenings when it was not the first model (Llm:SecondScreenerModel, #792), so
// kappa is agreement between two models; it is left out when one model made both. It keeps the seed of the audit sample
// (MultivocalSecondScreening.SeedOf) and the share and smallest size of each pool's sample, both null in a run screened
// before 23 Nov 2026, when every source was screened twice. Kappa for both pools together is over the audit sample
// only, never the targeted second screenings (in an older run, over every source). With a formal pool it also has each
// pool's kappa and the version of the prompt for academic records, and it holds the pilot check's warnings
// (MultivocalPilotCheck), one per pool; these are null and left out otherwise.
public sealed class GreyScreening
{
    public string Address { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";

    public string Decision { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public string? Summary { get; set; }
    public string? ExclusionReason { get; set; }
    public string? Confidence { get; set; }

    public bool Uncertain { get; set; }

    public string? DuplicateOf { get; set; }
    public ScreeningAnswer? First { get; set; }

    public ScreeningAnswer? Second { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SecondReason { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AuditSample { get; set; }
    public List<string>? InjectionFlags { get; set; }
    public bool FromCache { get; set; }

    public string? ModelDecision { get; set; }

    public bool Reviewed { get; set; }
    public string? ReviewerNote { get; set; }
    public DateTime? ReviewedUtc { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Formal { get; set; }

    public bool NeedsLook => Uncertain && !Reviewed;
}

public sealed class MultivocalScreeningFile
{
    public Guid RunId { get; set; }
    public DateTime ScreenedUtc { get; set; }
    public string PromptVersion { get; set; } = "";
    public string Model { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SecondModel { get; set; }

    [JsonIgnore]
    public bool HasSecondModel => MethodsSectionWriter.TwoScreeningModels(Model, SecondModel);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Temperature { get; set; }

    [JsonIgnore]
    public string TemperatureText => Temperature ?? MethodsSectionWriter.ZeroTemperature;

    public string InclusionCriteria { get; set; } = "";
    public string ExclusionCriteria { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AuditSeed { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? AuditShare { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AuditMinimum { get; set; }

    public double? Kappa { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? KappaGrey { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? KappaFormal { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FormalPromptVersion { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Warnings { get; set; }

    public List<GreyScreening> Sources { get; set; } = new();

    public int Count(string decision) => Sources.Count(s => s.Decision == decision);
}
