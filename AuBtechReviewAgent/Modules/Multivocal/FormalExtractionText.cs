using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The text a formal (academic) source is extracted from (block I-5). A long open full text is not sent whole: the model
// gets its first passages, where a paper's title, authors and abstract are, and the passages most relevant to the
// topic, the source's purpose (G12), the review's questions and the map's attributes, chosen as the systematic review
// chooses the passages of its MMAT extraction (GroundingContextBuilder.SelectChunks). Every passage is copied from the
// kept text, which is its passages joined by a blank line (as MultivocalPages.AsPaper reads it), so a quote found in
// what was sent is also found in the kept text the later checks read. An abstract, or a short full text, is sent whole.
public static class FormalExtractionText
{
    public const int WholeUpTo = 8_000;

    public const int LeadPassages = 2;

    public const int RelevantPassages = 12;

    private const string PurposeWords = "aim purpose objective goal propose present paper article contribution";

    public static TextForModel Select(string text, string? basis, MultivocalPlan plan, MapVersion map)
    {
        if (basis != MultivocalPages.FullTextBasis || text.Length <= WholeUpTo) return new TextForModel(text, null);
        var passages = PassageSelection.Paragraphs(text);
        if (passages.Count <= LeadPassages + RelevantPassages) return new TextForModel(text, null);
        var chosen = passages.Take(LeadPassages)
            .Concat(PassageSelection.MostRelevant(text, passages.Skip(LeadPassages).ToList(), Terms(plan, map), RelevantPassages));
        return PassageSelection.Join(text, chosen, passages.Count, "the full text");
    }

    public static HashSet<string> Terms(MultivocalPlan plan, MapVersion map) => TextRelevance.Terms(string.Join(" ", new[] { plan.Topic, PurposeWords }
        .Concat(plan.Numbered().Select(q => q.Question.Text))
        .Concat(map.Attributes.SelectMany(a => new[] { a.Name, a.Description }.Concat(a.Values)))));
}
