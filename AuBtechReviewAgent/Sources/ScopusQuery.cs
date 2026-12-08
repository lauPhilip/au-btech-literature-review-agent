using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The Boolean string Scopus is sent for a search string (issue #1203). Words are joined with AND, as before, except two
// words that the string coordinates with "and" or "or" as alternatives: "SIEM and SOAR" becomes (SIEM OR SOAR), and a
// list such as "SIEM, SOAR and SOC" one block of three. Joined with AND, every word of such a pair was required, so a
// string about two related tools found only papers that name both. A pair is coordinated only when both words are
// acronyms, or each stands alone between small words, commas or the ends of the string: in "large language models
// and knowledge graphs" the two words belong to longer terms, which the string asks for together, so that stays AND.
// The words and, or and not never reach Scopus as words, since it reads them as operators (issue #1122).
public static class ScopusQuery
{
    private static readonly string[] Operators = { "and", "or", "not" };
    private static readonly HashSet<string> Small = new(StringComparer.OrdinalIgnoreCase)
    { "a", "an", "the", "in", "for", "of", "on", "to", "with", "within", "from", "by", "using", "via", "across", "at" };

    private sealed record Token(string Word, bool Comma, bool Operator);

    public static string Build(string query)
    {
        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => new Token(t.Trim(',', ';'), t.EndsWith(',') || t.EndsWith(';'), false))
            .Where(t => t.Word.Length > 0)
            .Select(t => t with { Operator = Operators.Contains(t.Word, StringComparer.OrdinalIgnoreCase) })
            .ToList();
        var block = Enumerable.Range(0, tokens.Count).ToArray();
        for (int i = 1; i < tokens.Count - 1; i++)
        {
            if (!tokens[i].Operator || tokens[i].Word.Equals("not", StringComparison.OrdinalIgnoreCase)) continue;
            var members = new List<int> { i - 1 };
            for (int j = i - 2; j >= 0 && tokens[j].Comma && !tokens[j].Operator; j--) members.Insert(0, j);
            members.Add(i + 1);
            if (members.Any(m => tokens[m].Operator) || !Coordinated(tokens, members)) continue;
            foreach (int m in members) block[m] = block[members[0]];
        }
        var words = Enumerable.Range(0, tokens.Count).Where(i => !tokens[i].Operator).ToList();
        return string.Join(" AND ", words.GroupBy(i => block[i]).Select(g => g.Count() == 1
            ? tokens[g.First()].Word
            : $"({string.Join(" OR ", g.Select(i => tokens[i].Word))})"));
    }

    private static bool Coordinated(List<Token> tokens, List<int> members)
    {
        if (members.All(m => Acronym(tokens[m].Word))) return true;
        int first = members[0], last = members[^1];
        bool openBefore = first == 0 || Small.Contains(tokens[first - 1].Word) || tokens[first - 1].Comma;
        bool openAfter = last == tokens.Count - 1 || Small.Contains(tokens[last + 1].Word) || tokens[last].Comma;
        return openBefore && openAfter;
    }

    private static bool Acronym(string word) =>
        word.Length >= 2 && word.Count(char.IsUpper) >= 2 && word.All(c => char.IsUpper(c) || char.IsDigit(c) || c == 's' || c == '-');
}
