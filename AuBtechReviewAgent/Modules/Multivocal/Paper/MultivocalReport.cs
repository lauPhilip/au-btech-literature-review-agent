using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The report of a multivocal run (MLR block G, G14), as data: the page shows it and ToMarkdown writes it to
// multivocal-report.md for the archive. A report has lines under the title (run, dates, method, protocol fingerprint)
// and sections with a heading level of 2 or 3; a section holds blocks of kind "paragraph", "quote", "list" or "table".
// Every sentence is written in code from the run's files, loaded into one input record, never by the model; the only
// model text in it is the themes' names and descriptions, which say so, and every quotation is a finding whose quote
// was found in the kept page text. A RepositoryRow is one source of the source repository, which the paper's appendix
// also shows (issue #1445).
public sealed class ReportBlock
{
    public string Kind { get; init; } = "paragraph";
    public string Text { get; init; } = "";
    public IReadOnlyList<string> Items { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Headers { get; init; } = Array.Empty<string>();
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = Array.Empty<IReadOnlyList<string>>();

    public static ReportBlock Paragraph(string text) => new() { Kind = "paragraph", Text = text };
    public static ReportBlock Quote(string text) => new() { Kind = "quote", Text = text };
    public static ReportBlock List(IEnumerable<string> items) => new() { Kind = "list", Items = items.ToList() };
    public static ReportBlock Table(IEnumerable<string> headers, IEnumerable<IEnumerable<string>> rows) =>
        new() { Kind = "table", Headers = headers.ToList(), Rows = rows.Select(r => (IReadOnlyList<string>)r.ToList()).ToList() };
}

public sealed class ReportSection
{
    public string Heading { get; init; } = "";
    public int Level { get; init; } = 2;
    public List<ReportBlock> Blocks { get; } = new();
}

public sealed class MultivocalReport
{
    public string Title { get; init; } = "";

    public List<string> Meta { get; } = new();
    public List<ReportSection> Sections { get; } = new();

    public string ToMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {Title}").AppendLine();
        foreach (var line in Meta) sb.AppendLine($"- {line}");
        sb.AppendLine();
        foreach (var section in Sections)
        {
            sb.AppendLine($"{new string('#', section.Level)} {section.Heading}").AppendLine();
            foreach (var block in section.Blocks)
            {
                switch (block.Kind)
                {
                    case "quote":
                        sb.AppendLine($"> {block.Text}");
                        break;
                    case "list":
                        foreach (var item in block.Items) sb.AppendLine($"- {item}");
                        break;
                    case "table":
                        sb.AppendLine($"| {string.Join(" | ", block.Headers.Select(Cell))} |");
                        sb.AppendLine($"|{string.Concat(block.Headers.Select(_ => "---|"))}");
                        foreach (var row in block.Rows) sb.AppendLine($"| {string.Join(" | ", row.Select(Cell))} |");
                        break;
                    default:
                        sb.AppendLine(block.Text);
                        break;
                }
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }

    private static string Cell(string text) => text.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
}

public sealed record RepositoryRow(int Number, string Title, string Kind, string Tier, string Quality, string Url, string Accessed, string Wayback);

public sealed record MultivocalReportInput(
    PlannedRun Planned,
    MultivocalLedger Ledger,
    MultivocalScreeningFile Screening,
    MultivocalPagesFile Pages,
    MultivocalQualityFile Quality,
    MultivocalMapFile Map,
    MultivocalExtractionFile Extraction,
    MultivocalSynthesisFile Synthesis);

internal static class ReportSectionExtensions
{
    public static ReportSection With(this ReportSection section, ReportBlock block)
    {
        section.Blocks.Add(block);
        return section;
    }
}
