using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The rules that turn what the sources name in an open attribute into names that can be counted (#466). In the real run
// 50e9a8e3 the table of tools counted "Claude Code, OpenCode, Amp, Kiro, Codex, Gemini CLI" as one tool, did not merge
// "MCP (Model Context Protocol) server" with MCP, and counted GPT-4, Python and RAG as tools. Three rules, in code, so
// the same extraction always gives the same counts, and every value they touch is on file in the extraction.
//
// Rule 1: a value that lists several names is split at commas, semicolons, " and ", " or ", " / ", " + " and " & "
// outside brackets, unless a part reads as a phrase (more than MaxNameWords words). Rule 2: for merging only, a
// trailing generic word such as "server", "toolkit", "framework" or "-based" is ignored, so "MCP-based systems" matches
// MCP while "Playwright MCP server" stays its own tool; a name with nothing else left stays itself. Rule 3: for an
// attribute about tools (its name and description ask for tools, not models or languages), a value that is a language
// model, a programming language, a method, a general term or a web address is not counted, by the short lists here. A
// model's name is a family, matched as the first word after an optional maker's name ("Anthropic Claude"), followed
// only by versions, sizes and variants; the other lists match a name's key (its letters and digits, lower case).
// Version is written to the extraction file: raise it when a rule or a list changes. Described gives the rules in plain
// words for the method and the data appendix.
public static class ToolNameRules
{
    public const string Version = "tool-names-v1";

    public const int MaxNameWords = 6;

    public const string LanguageModel = "language model", ProgrammingLanguage = "programming language", Method = "method",
        GeneralTerm = "general term", WebAddress = "web address";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly string[] Separators = { ", ", "; ", " and ", " or ", " / ", " + ", " & " };
    private static readonly Regex Filler = new(@"^(etc\.?|and more|and others|others|among others)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex GenericTail = new(@"(?:[\s\-]+(?:based|servers?|toolkits?|frameworks?|librar(?:y|ies)|platforms?|tools?|systems?))+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex TrailingBracket = new(@"\s*\([^()]*\)\s*$", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex ToolWords = new(@"\b(tools?|frameworks?|librar(y|ies)|platforms?|software|products?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex ModelOrLanguageWords = new(@"\b(models?|languages?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex ModelFamily = new(@"^(gpt|llama|qwen|deepseek|mistral|mixtral|codestral|gemma|gemini|claude|grok|phi|whisper|bert|roberta|clip|t5|falcon|vicuna|o\d)[\d.]*$", RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex ModelVariant = new(@"^(\d[\w.]*|[a-z]\d[\w.]*|instruct|chat|sonnet|opus|haiku|flash|pro|mini|nano|turbo|small|medium|large|base|vision|embedding|reasoning|fast|latest|preview|models?|continue|pretrained|checkpoints?|chinese|thinking|lite|ultra|plus|max)$", RegexOptions.CultureInvariant, Timeout);

    public static readonly IReadOnlySet<string> Makers = new HashSet<string>(StringComparer.Ordinal) { "openai", "anthropic", "google", "meta", "mistralai", "alibaba", "microsoft", "xai" };

    public static readonly IReadOnlySet<string> Languages = new HashSet<string>(StringComparer.Ordinal)
        { "python", "javascript", "typescript", "java", "rust", "golang", "sql", "r", "c", "kotlin", "swift", "ruby", "php", "bash" };

    public static readonly IReadOnlySet<string> Methods = new HashSet<string>(StringComparer.Ordinal)
    {
        "rag", "retrievalaugmentedgeneration", "react", "chainofthought", "cot", "mcts", "montecarlotreesearch", "finetuning",
        "promptengineering", "contextengineering", "fewshotprompting", "incontextlearning", "reinforcementlearning", "rlhf",
    };

    public static readonly IReadOnlySet<string> GeneralTerms = new HashSet<string>(StringComparer.Ordinal)
    {
        "llm", "llms", "largelanguagemodel", "largelanguagemodels", "locallargelanguagemodels", "languagemodel", "languagemodels",
        "ai", "genai", "generativeai", "agent", "agents", "aiagent", "aiagents", "llmagent", "llmagents",
    };

    public static bool IsToolAttribute(MapAttribute attribute) =>
        attribute.Open && ToolWords.IsMatch($"{attribute.Name} {attribute.Description}") && !ModelOrLanguageWords.IsMatch(attribute.Name);

    public static IReadOnlyList<string> Split(string value)
    {
        string text = (value ?? "").Trim();
        var parts = new List<string>();
        var sb = new StringBuilder();
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth = Math.Max(0, depth - 1);
            string? separator = depth == 0 ? Separators.FirstOrDefault(s => string.CompareOrdinal(text, i, s, 0, s.Length) == 0) : null;
            if (separator != null)
            {
                parts.Add(sb.ToString());
                sb.Clear();
                i += separator.Length - 1;
                continue;
            }
            sb.Append(c);
        }
        parts.Add(sb.ToString());
        var names = parts.Select(p => Regex.Replace(p.Trim(), @"^(and|or)\s+", "", RegexOptions.CultureInvariant, Timeout).Trim().TrimEnd('.', ',').Trim())
            .Where(p => p.Length > 0 && !Filler.IsMatch(p)).ToList();
        if (names.Count < 2 || names.Any(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > MaxNameWords)) return new[] { text };
        return names.Distinct(StringComparer.Ordinal).ToList();
    }

    public static string WithoutGenericTail(string name)
    {
        string stripped = GenericTail.Replace(name ?? "", "").Trim();
        return Key(stripped).Length == 0 ? (name ?? "").Trim() : stripped;
    }

    public static string? NotATool(string name)
    {
        string text = (name ?? "").Trim();
        if (Regex.IsMatch(text, @"^(https?://|www\.)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout)) return WebAddress;
        string bare = TrailingBracket.Replace(text, "").Trim();
        if (bare.Length == 0) bare = text;
        string key = Key(bare);
        if (Languages.Contains(key)) return ProgrammingLanguage;
        if (Methods.Contains(key)) return Method;
        if (GeneralTerms.Contains(key)) return GeneralTerm;
        return IsModel(bare) ? LanguageModel : null;
    }

    public static bool IsModel(string name)
    {
        var words = Regex.Split((name ?? "").ToLowerInvariant(), @"[\s\-_:/]+", RegexOptions.CultureInvariant, Timeout).Where(w => w.Length > 0).ToList();
        int at = words.Count > 1 && Makers.Contains(words[0]) ? 1 : 0;
        return at < words.Count && ModelFamily.IsMatch(words[at]) && words.Skip(at + 1).All(ModelVariant.IsMatch);
    }

    public static string Key(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in ReviewInputGuard.WithoutInvalidCodePoints(text ?? "").Normalize(NormalizationForm.FormKC))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    public static string Described =>
        $"Before counting, a value that listed several names was split at commas, semicolons, \"and\", \"or\", \"/\", \"+\" and \"&\" outside brackets, unless a part read as a phrase (more than {MaxNameWords} words); " +
        "names were matched ignoring case, punctuation, spaces and a trailing generic word (server, toolkit, framework, library, platform, tool, system, -based), and \"X (Y)\" matched both X and Y; " +
        "and for an attribute about tools, a value that is a language model (a known model family followed only by versions, sizes and variants), a programming language, a method, a general term or a web address was not counted, " +
        $"by the short lists in the tool's code (rules {Version}).";
}
