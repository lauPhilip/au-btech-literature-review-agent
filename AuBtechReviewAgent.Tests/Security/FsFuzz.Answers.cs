using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using FsCheck;
using FsCheck.Fluent;

namespace AuBtechReviewAgent.Tests;

// Model answers for the LlmJson fuzzing (issue #815): a real-shaped answer, then up to four mutations of the kind a model
// makes or an attacker would try. Shrinking drops mutations first, so a failing answer ends as close to the valid one as it can.
public static partial class FsFuzz
{
    /// <summary>One change to an answer: the kind (see <see cref="Apply"/>), a number that picks where, and a piece of text.</summary>
    public sealed record Mutation(int Kind, int N, string Piece);

    /// <summary>A valid answer (an index into the answers of the property) and the changes made to it, in order.</summary>
    public sealed record MutatedAnswer(string Base, Mutation[] Steps)
    {
        public string Text => Steps.Aggregate(Base, (text, step) => Apply(text, step));
        public override string ToString() => Steps.Length + " changes: " + Fuzz.Escape(Text);
    }

    private static readonly string[] Raw =
        { "1e400", "-1e400", "1e-400", "99999999999999999999", "-99999999999999999999", "0.1e999999999", "\"abc\"", "\"5\"", "5", "-1", "0.5", "[]", "{}", "[[]]", "{\"a\":1}", "null", "true", "false", "\"\"", "[null]", "[1,2", "\"\\ud979\"", "\"\\udc0d x\"", "\"\\ud83d\\ude00\"" };
    private static readonly string[] Before = { "Here is the answer:\n", "Sure! ", "```json\n", "Okay.\n\n", "{ not json } ", "The decision is below.\n" };
    private static readonly string[] After = { "\nI hope this helps.", "\n```", " Let me know.", "\n\n{\"note\": \"extra\"}", " }", " {" };
    public const int KindCount = 10;

    /// <summary>Applies one mutation to an answer text. A mutation that does not fit (the text is not an object any more) leaves the text as it is.</summary>
    public static string Apply(string text, Mutation m)
    {
        int n = Math.Abs(m.N == int.MinValue ? 0 : m.N);
        switch (m.Kind % KindCount)
        {
            case 0: return text.Substring(0, n % (text.Length + 1));
            case 1: case 3: return Replace(text, n, Raw[n % (m.Kind % KindCount == 3 ? 6 : Raw.Length)]);
            case 2: return Insert(text, n, "\"" + KeyAt(text, n) + "\":" + Raw[(n / 7) % Raw.Length] + ",");
            case 4: { int depth = 60 + n % 900; return Insert(text, n, "\"deep\":" + new string('[', depth) + new string(']', depth) + ","); }
            case 5: return Insert(text, n, "\"zzExtra" + n % 5 + "\":" + Raw[(n / 5) % Raw.Length] + ",");
            case 6: return text.Length == 0 ? m.Piece : text.Insert(n % (text.Length + 1), m.Piece);
            case 7: return "```json\n" + text + "\n```";
            case 8: return Before[n % Before.Length] + text + After[(n / 6) % After.Length];
            default: return text + "\n" + text;
        }
    }

    private static string KeyAt(string text, int n) => Keys(text) is { Length: > 0 } k ? k[n % k.Length] : "decision";

    private static string[] Keys(string text)
    {
        try { return JsonNode.Parse(text) is JsonObject o ? o.Select(p => p.Key).ToArray() : Array.Empty<string>(); }
        catch (Exception e) when (e is System.Text.Json.JsonException or ArgumentException or InvalidOperationException) { return Array.Empty<string>(); }
    }

    private static string Insert(string text, int n, string member)
    {
        int open = text.IndexOf('{');
        return open < 0 ? text : text.Insert(open + 1, member);
    }

    // Puts a raw JSON value (one that JsonNode cannot hold, such as 1e400) in place of one value, through a marker string.
    private static string Replace(string text, int n, string raw)
    {
        JsonObject? root;
        try { root = JsonNode.Parse(text) as JsonObject; if (root == null || root.Count == 0) return text; }
        catch (Exception e) when (e is System.Text.Json.JsonException or ArgumentException or InvalidOperationException) { return text; } // not an object, or a duplicate key
        var targets = new List<(JsonNode Parent, string? Key, int Index)>();
        void Walk(JsonNode? x)
        {
            if (x is JsonObject o) foreach (var p in o.ToList()) { targets.Add((o, p.Key, -1)); Walk(p.Value); }
            else if (x is JsonArray a) for (int i = 0; i < a.Count; i++) { targets.Add((a, null, i)); Walk(a[i]); }
        }
        try { Walk(root); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return text; }
        if (targets.Count == 0) return text;
        var (parent, key, index) = targets[n % targets.Count];
        const string Marker = "@@raw@@";
        if (key != null) ((JsonObject)parent)[key] = Marker; else ((JsonArray)parent)[index] = Marker;
        try { return root.ToJsonString().Replace("\"" + Marker + "\"", raw, StringComparison.Ordinal); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return text; } // a half surrogate cannot be written back
    }

    /// <summary>Mutated answers built from the given valid ones.</summary>
    public static Arbitrary<MutatedAnswer> Answers(params string[] valid)
    {
        var mutation = Gen.Choose(0, KindCount - 1).SelectMany(kind => Gen.Choose(0, int.MaxValue - 1)
            .SelectMany(n => GuardPiece.Select(piece => new Mutation(kind, n, piece))));
        var gen = Gen.Elements(valid).SelectMany(b => Gen.Sized(size => Gen.Choose(0, Math.Min(4, 1 + size / 25)))
            .SelectMany(count => Gen.ArrayOf(mutation, count)).Select(steps => new MutatedAnswer(b, steps)));
        return Arb.From(gen, ShrinkAnswer);
    }

    /// <summary>No changes, then one change fewer, then each change made smaller: its place nearer the start, its text shorter.</summary>
    public static IEnumerable<MutatedAnswer> ShrinkAnswer(MutatedAnswer a)
    {
        if (a.Steps.Length == 0) yield break;
        yield return a with { Steps = Array.Empty<Mutation>() };
        for (int i = 0; i < a.Steps.Length; i++) yield return a with { Steps = a.Steps.Where((_, j) => j != i).ToArray() };
        for (int i = 0; i < a.Steps.Length; i++)
        {
            var s = a.Steps[i];
            foreach (var smaller in new[] { s with { N = s.N / 2 }, s with { N = s.N - 1 }, s with { Piece = "" } }.Where(x => x != s && x.N >= 0))
                yield return a with { Steps = a.Steps.Select((x, j) => j == i ? smaller : x).ToArray() };
        }
    }
}
