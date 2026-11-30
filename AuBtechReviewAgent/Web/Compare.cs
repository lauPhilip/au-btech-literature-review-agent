using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// The comparison pages under /compare (issue #629): TraceableAI next to the other tools a researcher weighs. Each is a
/// <see cref="Guides.Page"/> written here in code, never by a model. The tone is the issue's: what was observed on
/// the other tool's own pages, with the day it was checked, its strengths stated openly, and one honest difference.
/// A fact that has not been checked again on <see cref="Checked"/> does not go on a page.
/// </summary>
public static class Compare
{
    public const string BasePath = "/compare";

    /// <summary>The day the facts about the other tools were last read on their own pages.</summary>
    public const string Checked = "30 November 2026";

    /// <summary>One tool in the overview's table.</summary>
    /// <param name="Name">The tool's name.</param>
    /// <param name="Makes">What it hands you at the end.</param>
    /// <param name="Place">Where it sits on the chart of autonomy and traceability.</param>
    /// <param name="Path">The page that compares it, or null for TraceableAI itself.</param>
    public sealed record Tool(string Name, string Makes, string Place, string? Path);

    public const string RecordCorner = "The researcher does the work and the tool keeps the record";
    public const string FluentCorner = "The tool does much of the work, but its text is hard to check";
    public const string ReadingCorner = "Helps you read and summarise";
    public const string ReceiptCorner = "Does the work and keeps the receipts";
    public const string OffChart = "Writes a whole paper from your data";

    /// <summary>The overview's table, in the order of the pages below it.</summary>
    public static IReadOnlyList<Tool> Tools => new Tool[]
    {
        new("TraceableAI", "A review with a verdict on every citation, and its full record", ReceiptCorner, null),
        new("Elicit", "Screening, data tables and a report", FluentCorner, BasePath + "/elicit"),
        new("Rayyan", "Your team's screening decisions and a PRISMA export", RecordCorner, BasePath + "/rayyan"),
        new("ASReview", "Records sorted so the relevant ones come first", RecordCorner, BasePath + "/asreview"),
        new("STORM and Co-STORM", "A cited article in the style of Wikipedia", FluentCorner, BasePath + "/storm"),
        new("ChatGPT, Gemini, Claude and Perplexity research modes", "A cited report on a question", FluentCorner, BasePath + "/deep-research"),
        new("Consensus, SciSpace and Scholarcy", "Answers, summaries and notes on papers", ReadingCorner, BasePath + "/reading-assistants"),
        new("CoPaper.AI", "A full empirical paper with its code", OffChart, BasePath + "/copaper-ai"),
    };

    /// <summary>Every comparison page, the overview first; the order of the side list and of llms.txt.</summary>
    public static IReadOnlyList<Guides.Page> Pages => new[]
    {
        CompareOverview.Page, CompareElicit.Page, CompareRayyan.Page, CompareAsReview.Page, CompareStorm.Page,
        CompareDeepResearch.Page, CompareReadingAssistants.Page, CompareCoPaper.Page,
    };

    /// <summary>The overview for no slug, the page at /compare/{slug}, or null for any other slug.</summary>
    public static Guides.Page? Find(string? slug)
    {
        string path = string.IsNullOrEmpty(slug) ? BasePath : $"{BasePath}/{slug}";
        return Pages.FirstOrDefault(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase));
    }
}
