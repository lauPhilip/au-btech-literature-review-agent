using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The frame of a review's question (issue #1026): PICOC (population, intervention, comparison, outcome, context), the
// default for the fields the tool serves, or SPIDER (sample, phenomenon of interest, design, evaluation, research type)
// for qualitative questions, as Carrera-Rivera et al. (2022), Randles and Finnegan (2023) and Mannarath (2026) advise.
// The frame is optional: a run without one is exactly as before. Each element is one short line the reviewer approved,
// at most MaxElement characters, cleaned and scanned by ReviewInputGuard like every other field; an element left empty
// is dropped, and an unknown kind or element is an error, not a silent drop. The elements go into protocol.md, the
// methods' eligibility item (MethodsSentence, written in code) and AMSTAR 2 item 1, which reads Yes only when every
// element of the chosen frame is filled. A comparison that does not apply is stated as such ("none"), not left empty.
// Element keys and kinds are serialised in the ledger and the API, and must not change.
public sealed record FrameElement(string Key, string Name, string Hint);

public sealed record QuestionFrame(string Kind, Dictionary<string, string> Elements)
{
    public const string Picoc = "picoc", Spider = "spider", None = "none";
    public const int MaxElement = 200;

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<FrameElement>> Kinds = new Dictionary<string, IReadOnlyList<FrameElement>>(StringComparer.Ordinal)
    {
        [Picoc] = new FrameElement[]
        {
            new("population", "Population", "who or what is studied, such as small manufacturers"),
            new("intervention", "Intervention", "the technology, method or tool applied"),
            new("comparison", "Comparison", "what it is compared with, or \"none\""),
            new("outcome", "Outcome", "the effects or results of interest"),
            new("context", "Context", "the setting, such as an industry or a country"),
        },
        [Spider] = new FrameElement[]
        {
            new("sample", "Sample", "the people or groups studied"),
            new("phenomenon", "Phenomenon of interest", "the experience, behaviour or decision studied"),
            new("design", "Design", "how the studies collected their data, such as interviews"),
            new("evaluation", "Evaluation", "what the studies report, such as views or attitudes"),
            new("researchType", "Research type", "qualitative, quantitative or mixed methods"),
        },
    };

    [JsonIgnore]
    public string Label => Kind.ToUpperInvariant();

    [JsonIgnore]
    public IReadOnlyList<FrameElement> Parts => Kinds.TryGetValue(Kind, out var parts) ? parts : Array.Empty<FrameElement>();

    public string ValueOf(string key) => Elements.TryGetValue(key, out var value) ? value : "";

    [JsonIgnore]
    public IReadOnlyList<FrameElement> Missing => Parts.Where(p => ValueOf(p.Key).Length == 0).ToList();

    [JsonIgnore]
    public bool IsComplete => Parts.Count > 0 && Missing.Count == 0;

    public static QuestionFrame? Check(QuestionFrame? frame, Func<string, string?, string> clean, List<string> errors)
    {
        if (frame == null) return null;
        string kind = (frame.Kind ?? "").Trim().ToLowerInvariant();
        if (kind is "" or None) return null;
        if (!Kinds.TryGetValue(kind, out var parts))
        {
            errors.Add($"Question frame \"{Clip(kind)}\" is not one of: {Picoc}, {Spider}, {None}.");
            return null;
        }
        string label = kind.ToUpperInvariant();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in frame.Elements ?? new Dictionary<string, string>())
        {
            var part = parts.FirstOrDefault(p => p.Key.Equals((key ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            if (part == null)
            {
                errors.Add($"{label} has no element \"{Clip(key ?? "")}\"; its elements are {string.Join(", ", parts.Select(p => p.Key))}.");
                continue;
            }
            string text = clean($"{label} {part.Name.ToLowerInvariant()}", value);
            if (text.Length > 0) values[part.Key] = text;
        }
        return values.Count == 0 ? null : new QuestionFrame(kind, values);
    }

    public IEnumerable<string> ProtocolLines()
    {
        yield return $"- Question frame: {Label} ({NameList(Parts)})";
        foreach (var part in Parts) yield return $"  - {part.Name}: {(ValueOf(part.Key) is { Length: > 0 } v ? v : "not given")}";
    }

    public string MethodsSentence()
    {
        var given = Parts.Where(p => ValueOf(p.Key).Length > 0).Select(p => $"{p.Name.ToLowerInvariant()}, \"{ValueOf(p.Key).TrimEnd('.')}\"");
        string sentence = $"The review question was framed with {Label} ({NameList(Parts)}): {string.Join("; ", given)}.";
        return Missing.Count == 0 ? sentence : sentence + " " + char.ToUpperInvariant(MissingSentence()[0]) + MissingSentence()[1..] + ".";
    }

    public string MissingSentence() => Missing is { Count: > 0 } missing ? $"no {NameList(missing, "or")} {(missing.Count == 1 ? "was" : "were")} given" : "";

    private static string NameList(IReadOnlyList<FrameElement> parts, string last = "and")
    {
        var names = parts.Select(p => p.Name.ToLowerInvariant()).ToList();
        return names.Count <= 1 ? string.Concat(names) : string.Join(", ", names.Take(names.Count - 1)) + $" {last} " + names[^1];
    }

    private static string Clip(string text) => text.Length > 30 ? string.Create(CultureInfo.InvariantCulture, $"{text[..30]}…") : text;
}
