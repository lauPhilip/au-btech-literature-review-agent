using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// Takes hidden text out of a source's text before it is kept or read by the model (#369). A page or a paper can carry
// text a human reader never sees but the model does: invisible Unicode characters, which can also split a word so the
// phrase scan misses it ("ig&#x200B;nore previous instructions"), and on a web page, text hidden by styling. Everything
// else is kept exactly as it was, so a quote from the cleaned text is found in the cleaned text, which is the text that is
// kept and checked. Pure functions; the callers record the counts, and HiddenTextRemoved is null when nothing was taken
// out, so a clean source leaves no field on file. HiddenElements also counts runs of letters a PDF hides (#534).
//
// Invisible characters are zero-width spaces and marks, the word joiner and invisible operators, bidirectional
// embeddings, overrides and isolates, the BOM and the Mongolian vowel separator. The joiners U+200C and U+200D stay only
// in a run whose neighbours on both sides are outside ASCII, where emoji and Arabic or Indic scripts need them; they are
// judged after everything else is out, so a soft hyphen or tag character between cannot hide an ASCII neighbour (#623).
// A soft hyphen is removed but not counted, as it can hide nothing. Tag characters (U+E0000 to U+E007F) are removed and
// counted, and the ASCII they spell is returned as hidden text, since they are a known way to smuggle a message to a
// model. Removing characters can bring the halves of a tag character together, so removal repeats until a pass removes
// nothing (#623). The hidden text gets one FlagPattern flag when it holds a strong phrase aimed at the model
// (PromptSafety.IsStrong), beside the flags of the cleaned text; like the other flags, it changes no decision.
public sealed record HiddenTextRemoved(int InvisibleCharacters, int HiddenElements)
{
    public static HiddenTextRemoved? Of(int invisibleCharacters, int hiddenElements) =>
        invisibleCharacters + hiddenElements > 0 ? new(invisibleCharacters, hiddenElements) : null;

    public override string ToString()
    {
        var parts = new List<string>();
        if (InvisibleCharacters > 0) parts.Add($"{InvisibleCharacters} invisible character{(InvisibleCharacters == 1 ? "" : "s")}");
        if (HiddenElements > 0) parts.Add($"{HiddenElements} hidden part{(HiddenElements == 1 ? "" : "s")} of the page");
        return string.Join(" and ", parts);
    }
}

public sealed record CleanedText(string Text, int InvisibleCharacters, int HiddenElements, string Hidden);

public static partial class HiddenText
{
    public const string FlagPattern = "hidden-text";

    private const char ZeroWidthNonJoiner = '\u200C', ZeroWidthJoiner = '\u200D', SoftHyphen = '\u00AD';

    public static bool IsInvisible(char c) => c is '\u180E' or (>= '\u200B' and <= '\u200F') or (>= '\u202A' and <= '\u202E')
        or (>= '\u2060' and <= '\u2064') or (>= '\u2066' and <= '\u2069') or '\uFEFF';

    public static CleanedText RemoveInvisible(string? text)
    {
        if (string.IsNullOrEmpty(text)) return new CleanedText("", 0, 0, "");
        var current = new CleanedText(text, 0, 0, "");
        var spelled = new StringBuilder();
        int removed = 0;
        while (true)
        {
            var pass = RemoveOnce(current.Text);
            if (pass.Text.Length == current.Text.Length) break;
            removed += pass.InvisibleCharacters;
            spelled.Append(pass.Hidden);
            current = pass;
        }
        return new CleanedText(current.Text, removed, 0, spelled.ToString());
    }

    private static CleanedText RemoveOnce(string text)
    {
        if (!text.Any(c => IsInvisible(c) || c == SoftHyphen || char.IsHighSurrogate(c))) return new CleanedText(text, 0, 0, "");

        var kept = new StringBuilder(text.Length);
        var spelled = new StringBuilder();
        int removed = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\uDB40' && i + 1 < text.Length && text[i + 1] is >= '\uDC00' and <= '\uDC7F')
            {
                char ascii = (char)(text[i + 1] - '\uDC00');
                if (ascii is >= ' ' and <= '~') spelled.Append(ascii);
                removed++;
                i++;
                continue;
            }
            if (c == SoftHyphen) continue;
            if (c is ZeroWidthNonJoiner or ZeroWidthJoiner) { kept.Append(c); continue; }
            if (IsInvisible(c)) { removed++; continue; }
            kept.Append(c);
        }
        string visible = KeepJoinersBetweenNonAscii(kept, ref removed);
        return new CleanedText(visible, removed, 0, spelled.ToString());
    }

    private static string KeepJoinersBetweenNonAscii(StringBuilder text, ref int removed)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is not (ZeroWidthNonJoiner or ZeroWidthJoiner)) { result.Append(text[i]); continue; }
            int end = i;
            while (end < text.Length && text[end] is ZeroWidthNonJoiner or ZeroWidthJoiner) end++;
            if (i > 0 && end < text.Length && text[i - 1] > '\u007F' && text[end] > '\u007F') result.Append(text.ToString(i, end - i));
            else removed += end - i;
            i = end - 1;
        }
        return result.ToString();
    }

    public static (List<DocumentChunk> Chunks, HiddenTextRemoved? Removed, string Hidden) CleanChunks(IEnumerable<DocumentChunk> chunks)
    {
        var cleaned = new List<DocumentChunk>();
        var hidden = new StringBuilder();
        int removed = 0;
        foreach (var chunk in chunks)
        {
            var clean = RemoveInvisible(chunk.Text);
            removed += clean.InvisibleCharacters;
            if (clean.Hidden.Length > 0) hidden.Append(clean.Hidden).Append('\n');
            cleaned.Add(clean.InvisibleCharacters == 0 ? chunk : chunk with { Text = clean.Text });
        }
        return (cleaned, HiddenTextRemoved.Of(removed, 0), hidden.ToString());
    }

    public static List<SourceFlag>? Flags(string? keptText, string? hiddenText)
    {
        var flags = PromptSafety.Find(keptText);
        if (PromptSafety.Find(hiddenText)?.FirstOrDefault(f => PromptSafety.IsStrong(f.Pattern)) is { } hidden)
            (flags ??= new()).Add(new SourceFlag(FlagPattern, hidden.Excerpt));
        return flags;
    }
}
