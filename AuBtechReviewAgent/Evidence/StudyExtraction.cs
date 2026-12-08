using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The extraction and MMAT appraisal of one included paper, as written to extraction.json. Every value has the sentence
// from the paper that supports it, and QuoteVerified says whether that sentence was found word for word in the text the
// model was shown. An appraisal answer is yes, no or cant_tell (MMAT's own options); the category is one of MMAT's five
// or not_empirical. A key finding names the research question it bears on ("RQ1" or "none", checked in code) only in a
// run with research questions, and Kind is "contrary" for a result against the study's main finding or the condition
// under which its results differ (#1181), and null otherwise. Note says what the code did beyond the model's answer, Acronyms the long forms the code
// wrote out from the paper itself (#984), and FromCache that the extraction was reused (same prompt, version and model).
// Fields holds the reviewer's own extraction fields in their order (#1028, StudyExtractor.Fields.cs), and is left out of
// a run without them, so its extraction.json is as before.
public class EvidencedValue
{
    public string Value { get; set; } = "";
    public string Quote { get; set; } = "";
    public bool QuoteVerified { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Question { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kind { get; set; }
}

public class AppraisalAnswer
{
    public string Id { get; set; } = "";
    public string Criterion { get; set; } = "";
    public string Answer { get; set; } = "";
    public string Quote { get; set; } = "";
    public bool QuoteVerified { get; set; }
}

public class StudyExtraction
{
    public int ReferenceNumber { get; set; }
    public string PaperId { get; set; } = "";
    public string Title { get; set; } = "";
    public string EvidenceBasis { get; set; } = "";
    public string StudyType { get; set; } = "";
    public EvidencedValue Method { get; set; } = new();
    public EvidencedValue Sample { get; set; } = new();
    public List<EvidencedValue> KeyFindings { get; set; } = new();
    public EvidencedValue Limitations { get; set; } = new();

    public string AppraisalCategory { get; set; } = "";
    public List<AppraisalAnswer> Appraisal { get; set; } = new();
    public string? Error { get; set; }
    public string? Note { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Acronyms { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? FromCache { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ExtractedField>? Fields { get; set; }

    [JsonIgnore] public int AppraisalYes => Appraisal.Count(a => a.Answer == "yes");
}
