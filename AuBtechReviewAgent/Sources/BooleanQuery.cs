using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// A search string written as concept blocks (issue #1027): `("knowledge graph" OR ontology OR LLM*) AND ("fault diagnosis"
// OR troubleshooting)`. Synonyms of one concept are joined with OR inside brackets, concepts with AND between them, a phrase
// is in double quotes, and a single word may end in * for its word endings. The operators are written in capitals. NOT is
// not offered, as one wrong NOT silently drops studies. A string with no bracket, quote or capital AND/OR is a plain string
// and keeps the behaviour it had before (TryParse gives null, LooksBoolean false); one that looks Boolean but breaks these
// rules is refused, so the model is asked again, and a reviewer's string is sent as its plain words (Words).
// Code, not the model, writes the string each database is sent: Scopus TITLE-ABS-KEY(...), IEEE Xplore and OpenAlex their
// own Boolean search, arXiv each term as all:, and Semantic Scholar and Crossref, which rank by keywords without Boolean
// logic, the first term of each block (Plain; wiki page 03). OpenAlex reads AND, OR, brackets and quoted phrases but
// no wildcard (it stems words itself), and arXiv needs its all: field before every term.
public sealed record BooleanTerm(string Text, bool Phrase, bool Truncated);

public sealed class BooleanQuery
{
    public const int MaxBlocks = 4, MaxTermsPerBlock = 10, MaxTermLength = 60, MaxPhraseWords = 6, MinTruncatedStem = 4;

    private const string BadTerm = "each term must be a word, or a phrase in quotes without *, and * may only end a word of 4 or more letters";

    public IReadOnlyList<IReadOnlyList<BooleanTerm>> Blocks { get; }

    private BooleanQuery(List<IReadOnlyList<BooleanTerm>> blocks) => Blocks = blocks;

    public static bool LooksBoolean(string query) =>
        query.IndexOfAny(new[] { '(', ')', '"' }) >= 0
        || query.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => w is "AND" or "OR" or "NOT");

    public static string Words(string query) => !LooksBoolean(query) ? query
        : string.Join(' ', query.Split(new[] { ' ', '(', ')', '"' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.TrimEnd('*')).Where(w => w.Length > 0 && w is not ("AND" or "OR" or "NOT")));

    public static BooleanQuery? TryParse(string query) => Parse(query, out var parsed) == null ? parsed : null;

    public static string? Parse(string query, out BooleanQuery? parsed)
    {
        parsed = null;
        if (!LooksBoolean(query)) return "it has no brackets, quotes or capital AND/OR";
        var tokens = Tokenize(query, out string? problem);
        if (tokens == null) return problem;
        var blocks = new List<IReadOnlyList<BooleanTerm>>();
        int i = 0;
        while (true)
        {
            var block = new List<BooleanTerm>();
            if (i < tokens.Count && tokens[i] is "(")
            {
                i++;
                while (true)
                {
                    if (i >= tokens.Count || Term(tokens[i]) is not { } term) return BadTerm;
                    block.Add(term);
                    i++;
                    if (i < tokens.Count && tokens[i] is "OR") { i++; continue; }
                    if (i < tokens.Count && tokens[i] is ")") { i++; break; }
                    return "terms inside brackets must be joined with OR";
                }
            }
            else if (i < tokens.Count && Term(tokens[i]) is { } single) { block.Add(single); i++; }
            else return BadTerm;
            if (block.Count > MaxTermsPerBlock) return $"a concept may have at most {MaxTermsPerBlock} terms";
            blocks.Add(block);
            if (i == tokens.Count) break;
            if (tokens[i] is not "AND") return "concepts must be joined with AND (NOT is not used)";
            i++;
        }
        if (blocks.Count > MaxBlocks) return $"use at most {MaxBlocks} concepts";
        parsed = new BooleanQuery(blocks);
        return null;
    }

    private static List<string>? Tokenize(string query, out string? problem)
    {
        problem = null;
        var tokens = new List<string>();
        int i = 0;
        while (i < query.Length)
        {
            char c = query[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c is '(' or ')') { tokens.Add(c.ToString()); i++; continue; }
            if (c == '"')
            {
                int end = query.IndexOf('"', i + 1);
                if (end < 0) { problem = "a quote is not closed"; return null; }
                tokens.Add(query[i..(end + 1)]);
                i = end + 1;
                continue;
            }
            int start = i;
            while (i < query.Length && !char.IsWhiteSpace(query[i]) && query[i] is not ('(' or ')' or '"')) i++;
            tokens.Add(query[start..i]);
        }
        return tokens;
    }

    private static BooleanTerm? Term(string token)
    {
        if (token is "AND" or "OR" or "NOT" or "(" or ")") return null;
        if (token.StartsWith('"'))
        {
            string phrase = string.Join(' ', token.Trim('"').Split(' ', StringSplitOptions.RemoveEmptyEntries));
            int words = phrase.Split(' ').Length;
            if (phrase.Length == 0 || phrase.Length > MaxTermLength || words > MaxPhraseWords || phrase.Contains('*')) return null;
            return new BooleanTerm(phrase, words > 1, false);
        }
        bool truncated = token.EndsWith('*');
        string word = token.TrimEnd('*');
        if (word.Length == 0 || word.Length > MaxTermLength || word.Contains('*')) return null;
        if (!word.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '\'' or '.' or '/' or '+')) return null;
        if (truncated && word.Length < MinTruncatedStem) return null;
        return new BooleanTerm(word, false, truncated);
    }

    public string Standard() => Join(t => (t.Phrase ? $"\"{t.Text}\"" : t.Text) + (t.Truncated ? "*" : ""));

    public string ForScopus() => $"TITLE-ABS-KEY({Standard()})";

    public string ForIeee() => Standard();

    public string ForOpenAlex() => Join(t => t.Phrase ? $"\"{t.Text}\"" : t.Text);

    public string ForArxiv() => Join(t => "all:" + (t.Phrase ? $"\"{t.Text}\"" : t.Text));

    public string Plain() => string.Join(' ', Blocks.Select(b => b[0].Text));

    private string Join(Func<BooleanTerm, string> write)
    {
        var sb = new StringBuilder();
        for (int b = 0; b < Blocks.Count; b++)
        {
            if (b > 0) sb.Append(" AND ");
            var terms = Blocks[b].Select(write).ToList();
            sb.Append(terms.Count == 1 ? terms[0] : $"({string.Join(" OR ", terms)})");
        }
        return sb.ToString();
    }
}
