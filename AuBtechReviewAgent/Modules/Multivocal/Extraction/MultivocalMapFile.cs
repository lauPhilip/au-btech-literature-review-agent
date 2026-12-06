using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The systematic map of a multivocal run (multivocal-map.json, in the run archive): every version in order, who made it
// ("model" or "reviewer") and when, how many sources the model saw, what code changed in the model's proposal, and
// which version was fixed for the extraction (null until the reviewer fixes it).
//
// An attribute (G12, Table 10) is what is recorded about every source for one research question ("RQ1", "RQ1.1"), with
// the values it may take and whether a source can have several. An open attribute takes free text, such as a tool's
// name, because its values cannot be listed in advance. An attribute can answer other questions too, such as "how often
// is each practice mentioned?" for the practice attribute: a question that only counts another attribute's values gets
// no attribute of its own. Its property names are the file's JSON names and must not change.
public sealed class MapAttribute
{
    public string Name { get; set; } = "";

    public string Question { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> Values { get; set; } = new();
    public bool Multiple { get; set; }
    public bool Open { get; set; }

    public List<string> AlsoFor { get; set; } = new();

    public bool Serves(string question) => Question == question || AlsoFor.Contains(question);
}

public sealed class MapVersion
{
    public int Number { get; set; }
    public DateTime CreatedUtc { get; set; }

    public string By { get; set; } = "";
    public List<MapAttribute> Attributes { get; set; } = new();
}

public sealed class MultivocalMapFile
{
    public Guid RunId { get; set; }
    public string PromptVersion { get; set; } = "";
    public string Model { get; set; } = "";

    public int SourcesSeen { get; set; }

    public List<string> Notes { get; set; } = new();
    public List<MapVersion> Versions { get; set; } = new();

    public int? FixedVersion { get; set; }

    public MapVersion Latest => Versions[^1];
}
