using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The tables of the systematic review's main.tex: the evidence map (which studies contribute to which theme), the
// artifact as a TikZ figure, table or list outside the two columns (shrunk only when too wide or tall for the page,
// never blown up, #684), and the appendix after the references (#139). Section 3 keeps its text, flow diagram and
// charts and points to the appendix. NamesFor decides which appendix tables a run has, in order: A.1 the included
// studies, then the extraction (A.2, with a mark where the supporting quote was found) and appraisal (A.3, MMAT)
// tables, the seed studies, the search strategy per source (PRISMA 2020 item 7, from the search log) and the records
// per source (PRISMA-S items 15 and 16). The report page calls it too, so a pointer names the same table on the page
// and in the paper, and the names go to the PRISMA 2020 checklist. EvidenceMapNote gives the note under the evidence
// map as plain text, so the rapid brief's page prints the same words as main.tex (#1459).
//
// Columns are ragged right (Y), since justified text in a narrow column left gaps; titles are in sentence case as in
// the reference list (#567), with a short title whose key is in the note (#145); a database is named by its display
// name (#133); Table A.1 notes the venue's SJR quartile, or "not in SJR". A row ends with no space before it, so chktex
// does not read a full stop inside a sentence, and the reference numbers in a cell are one braced \cite, which Build
// resolves. The appendix is set in \small and each note returns to \small, so the tables match; the note explains the
// dagger only when a value carries one (#168). A study with the reviewer's own extraction fields (#1028) has them in a
// row under its own in Table A.2, so the table keeps its five columns and its width. A value or a
// study's findings that are missing read "not reported", never an empty cell or "(1) not reported" (#1167). A run made before protocols were written says so in its declarations.
public partial class PrismaReviewEngine
{
    public const string NoProtocolText = "No protocol was recorded for this run (it was made before protocols were written).";

    public const string AppraisalTableKey =
        "Columns 1 to 5 are the five MMAT 2018 criteria for the study's category, answered Yes, No or ? (can't tell). Met is the number answered Yes; it is not an overall score.";

    private string AppendixLatex(List<IncludedPaperMetricRow> records, ReviewState? state, out AppendixTableNames names)
    {
        var ab = new StringBuilder();
        ab.AppendLine(@"\small");
        ab.AppendLine(@"\begin{tabularx}{\textwidth}{>{\hsize=0.3\hsize}Y >{\hsize=0.7\hsize}Y >{\hsize=1.5\hsize}Y >{\hsize=1.2\hsize}Y >{\hsize=0.6\hsize}Y >{\hsize=1.7\hsize}Y}");
        ab.Append(PaperLatex.TableHead("Included studies", "tab:A.1", string.Join(" & ", ReportHeadings.IncludedColumns.Select(c => $"\\textbf{{{EscapeLatexText(c)}}}"))));
        foreach (var row in records)
        {
            string title = EscapeLatexText(ApaCitationBuilder.TitleAsGiven(row.Title))
                + (string.IsNullOrEmpty(row.IntegrityNote) ? "" : $"\\newline\\textit{{{EscapeLatexText(row.IntegrityNote)}}}");
            string summary = EscapeLatexText(row.Summary);
            string rationale = EscapeLatexText(row.InclusionRationale);
            string source = EscapeLatexText(CategoryLabel(row.Category) + "; " + VenueRank(row));
            string citation = EscapeLatexText(row.ApaCitation);
            ab.AppendLine($"{Cite(new[] { row.ReferenceNumber })} & {title} & {summary} & {rationale} & {source} & {citation}\\\\ \\addlinespace");
        }
        ab.AppendLine(@"\bottomrule");
        ab.AppendLine(@"\end{tabularx}");
        ab.AppendLine(@"\vspace{4pt}\noindent Table~\ref{tab:A.1} lists each included study with a short summary, the reason it was included, the database it came from with its venue's rank, and its reference.\par");
        ab.AppendLine(@"\noindent{\small " + EscapeLatexText(VenueRankNote) + @"\par}");
        names = NamesFor(state);
        if (state?.Extractions is { Count: > 0 } extractions)
        {
            ab.AppendLine(@"\vspace{10pt}");
            ab.Append(ExtractionTables(extractions));
        }
        else ab.AppendLine(@"\vspace{10pt}");
        if (names.Seed != null)
            ab.Append(SeedStudiesTable.Latex(state!.SeedChaining, LabelOf(names.Seed), EscapeLatexText));
        if (names.Search != null) ab.Append(SearchStrategy(state!, LabelOf(names.Search)));
        if (names.Counts != null) ab.Append(SourceCounts.Latex(SourceCounts.From(state!), LabelOf(names.Counts), EscapeLatexText, state!.Stats.ScreeningErrors));
        return ab.ToString();
    }

    public const string SecondaryNote =
        "A secondary study is a review of other studies (a systematic, scoping or literature review, a meta-analysis or a literature survey). It summarises the work of others and adds no new evidence, so an answer that rests on it is marked.";

    public const string VenueRankNote =
        "The rank is the venue's SCImago Journal Rank (SJR) quartile, matched on the journal's ISSN where the reference enrichment found one, else on the exact title. A venue marked not in SJR was not found in the SJR data: it may be a conference, a preprint server or an unlisted journal, and its standing was not checked. The Directory of Open Access Journals (DOAJ) was not checked.";

    public static string VenueRank(IncludedPaperMetricRow row) =>
        System.Text.RegularExpressions.Regex.IsMatch(row.Quartile ?? "", "^Q[1-4]$") ? $"SJR {row.Quartile}"
            : row.VenueType == "Preprints" ? "preprint, not in SJR" : "not in SJR";

    private string ArtifactLatex(ReviewArtifact artifact)
    {
        var sb = new StringBuilder();
        string title = EscapeLatexText(string.IsNullOrWhiteSpace(artifact.Title) ? "Artifact" : artifact.Title);
        sb.AppendLine(@"\vspace{6pt}");
        if (artifact.IsDiagram)
        {
            sb.AppendLine(@"\begin{figure}[H]");
            sb.AppendLine(@"\centering");
            sb.AppendLine(@"\adjustbox{max width=\linewidth, max totalheight=0.8\textheight}{%");
            sb.Append(ArtifactBuilder.ToTikz(artifact, EscapeLatexText));
            sb.AppendLine(@"}");
            string dashed = ArtifactLinks.DashedNote(artifact);
            sb.AppendLine($"\\caption{{{title}. {EscapeLatexText(artifact.Caption)}{(dashed.Length == 0 ? "" : " " + EscapeLatexText(dashed))}}}\\label{{fig:artifact}}");
            sb.AppendLine(@"\end{figure}");
        }
        else if (artifact.Kind == ArtifactKinds.Table && artifact.Columns.Count > 0)
        {
            string spec = string.Join(" ", artifact.Columns.Select(_ => "Y"));
            sb.AppendLine($"\\begin{{tabularx}}{{\\textwidth}}{{{spec}}}");
            sb.Append(PaperLatex.TableHead(title, "tab:artifact", string.Join(" & ", artifact.Columns.Select(c => $"\\textbf{{{EscapeLatexText(c)}}}"))));
            foreach (var row in artifact.Rows)
                sb.AppendLine(string.Join(" & ", row.Select(EscapeLatexText)) + @" \\ \addlinespace");
            sb.AppendLine(@"\bottomrule");
            sb.AppendLine(@"\end{tabularx}");
            if (!string.IsNullOrWhiteSpace(artifact.Caption))
                sb.AppendLine(@"\vspace{2pt}\noindent\small " + EscapeLatexText(artifact.Caption) + @"\normalsize");
        }
        else
        {
            sb.AppendLine($"\\noindent\\textbf{{{title}}}");
            if (!string.IsNullOrWhiteSpace(artifact.Caption)) sb.AppendLine(@"\par\noindent " + EscapeLatexText(artifact.Caption));
            sb.AppendLine(@"\begin{itemize}");
            foreach (var bullet in artifact.Bullets) sb.AppendLine(@"\item " + EscapeLatexText(bullet));
            sb.AppendLine(@"\end{itemize}");
        }
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    private static string Cite(IEnumerable<int> numbers) => @"{\cite{" + string.Join(",", numbers.Select(n => "ref" + n)) + "}}";

    private string EvidenceMapTable(ThematicCodebook book)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\vspace{6pt}");
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{>{\hsize=0.9\hsize}Y >{\hsize=1.4\hsize}Y >{\hsize=0.7\hsize}Y}");
        sb.Append(PaperLatex.TableHead(ReportHeadings.EvidenceMap, "tab:evidence-map", @"\textbf{Theme} & \textbf{Description} & \textbf{Studies}"));
        foreach (var t in book.Themes)
            sb.AppendLine($"{EscapeLatexText(t.Name)} & {EscapeLatexText(t.Description)} & {Cite(t.Studies)} \\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = EvidenceMapNote(book);
        if (note.Length > 0)
        {
            sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + EscapeLatexText(note) + @"\par}");
            sb.AppendLine(@"\normalsize");
        }
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    public static string EvidenceMapNote(ThematicCodebook book)
    {
        var notes = new List<string>();
        if (book.SecondCoding?.Kappa is double k)
            notes.Add($"Second coding by a second prompt of the same model: {Agreement.Figures(book.SecondCoding.Agreements, book.SecondCoding.CellsCompared, k)} study-theme decisions; this measures robustness to the prompt, not inter-rater reliability.");
        if (book.Uncoded.Count > 0)
            notes.Add("Not placed in a theme: " + string.Join("; ", book.Uncoded.Select(u => $"[{u.Reference}] {u.Reason.TrimEnd('.')}")) + ".");
        return string.Join(" ", notes);
    }

    private string ExtractionTables(IReadOnlyList<StudyExtraction> extractions)
    {
        static bool Unverified(EvidencedValue v) => !v.QuoteVerified && !v.Value.Equals("not reported", StringComparison.OrdinalIgnoreCase);
        static bool UnfoundField(ExtractedField f) => !f.QuoteVerified && f.Quote.Length > 0;
        static bool HasUnverifiedValue(StudyExtraction e) => e.Error == null && (new[] { e.Method, e.Sample }.Concat(e.KeyFindings).Any(Unverified) || (e.Fields ?? new()).Any(UnfoundField));
        string Fields(StudyExtraction e) => string.Join("; ", (e.Fields ?? new()).Select(f => $"\\textit{{{EscapeLatexText(f.Name)}}}: {EscapeLatexText(f.Value)}{(UnfoundField(f) ? "$^{\\dagger}$" : "")}"));
        static bool Reported(EvidencedValue v) => !string.IsNullOrWhiteSpace(v.Value) && !v.Value.Trim().Equals(StudyExtractor.NotReported, StringComparison.OrdinalIgnoreCase);
        string V(EvidencedValue v) => Reported(v) ? EscapeLatexText(v.Value) + (Unverified(v) ? "$^{\\dagger}$" : "") : StudyExtractor.NotReported;
        string Findings(StudyExtraction e) => e.KeyFindings.Where(Reported).ToList() is { Count: > 0 } found
            ? string.Join(" ", found.Select((f, i) => $"({i + 1}) {V(f)}")) : StudyExtractor.NotReported;
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{>{\hsize=0.25\hsize}Y >{\hsize=0.8\hsize}Y >{\hsize=1.1\hsize}Y >{\hsize=0.9\hsize}Y >{\hsize=1.95\hsize}Y}");
        sb.Append(PaperLatex.TableHead(ReportHeadings.ExtractionTable, "tab:A.2", @"\textbf{Ref.} & \textbf{Study type} & \textbf{Method} & \textbf{Sample} & \textbf{Key findings}"));
        foreach (var e in extractions)
        {
            if (e.Error != null)
            {
                sb.AppendLine($"{Cite(new[] { e.ReferenceNumber })} & \\multicolumn{{4}}{{l}}{{Extraction failed.}} \\\\ \\addlinespace");
                continue;
            }
            string findings = Findings(e);
            string type = SecondaryStudy.KindOf(e) is { } kind ? $"{e.StudyType} (secondary study: {kind})" : e.StudyType;
            bool fields = e.Fields is { Count: > 0 };
            sb.AppendLine($"{Cite(new[] { e.ReferenceNumber })} & {EscapeLatexText(type)} & {V(e.Method)} & {V(e.Sample)} & {findings} \\\\{(fields ? "" : " \\addlinespace")}");
            if (fields) sb.AppendLine($" & \\multicolumn{{4}}{{>{{\\raggedright\\arraybackslash}}p{{0.88\\textwidth}}}}{{{Fields(e)}}} \\\\ \\addlinespace");
        }
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        if (extractions.Any(HasUnverifiedValue))
            sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize $^{\dagger}$ The supporting quote given by the model was not found in the paper's text; treat the value with caution.\par}");
        if (extractions.Any(e => SecondaryStudy.KindOf(e) != null))
            sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + EscapeLatexText(SecondaryNote) + @"\par}");
        sb.AppendLine(@"\vspace{10pt}");

        string A(string answer) => answer switch { "yes" => "Yes", "no" => "No", _ => "{?}" };
        var appraised = extractions.Where(MethodsSectionWriter.ShowInAppraisalTable).ToList();
        if (appraised.Count > 0)
        {
            sb.AppendLine(@"\begin{tabularx}{\textwidth}{>{\hsize=0.4\hsize}Y >{\hsize=1.6\hsize}Y c c c c c c}");
            sb.AppendLine(PaperLatex.TableHead(ReportHeadings.AppraisalTable, "tab:A.3", @"\textbf{Ref.} & \textbf{Category} & \textbf{1} & \textbf{2} & \textbf{3} & \textbf{4} & \textbf{5} & \textbf{Met}").TrimEnd());
            foreach (var e in appraised)
            {
                string category = e.Error != null ? "not appraised" : e.AppraisalCategory.Replace('_', ' ');
                var cells = Enumerable.Range(0, 5).Select(i => i < e.Appraisal.Count ? A(e.Appraisal[i].Answer) : "--");
                string met = e.Appraisal.Count == 0 ? "--" : $"{e.AppraisalYes}/{e.Appraisal.Count}";
                sb.AppendLine($"{Cite(new[] { e.ReferenceNumber })} & {EscapeLatexText(category)} & {string.Join(" & ", cells)} & {met} \\\\");
            }
            sb.AppendLine(@"\bottomrule");
            sb.AppendLine(@"\end{tabularx}");
        }
        string notAppraised = MethodsSectionWriter.NotAppraisedNote(extractions, "--");
        string note = string.Join(" ", new[] { appraised.Count > 0 ? AppraisalTableKey : "", notAppraised }.Where(n => n.Length > 0));
        if (note.Length > 0)
            sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + EscapeLatexText(note.TrimEnd('.')) + @".\par}");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    private static string LabelOf(string table) => "tab:" + table["Table ".Length..];

    private static string SearchStrategy(ReviewState state, string label) =>
        SearchStrategyTable.Latex(state.SearchLogs, label, EscapeLatexText, state.MaxResultsPerSource,
            Math.Max(1, state.SearchPerspectives.Count), state.YearFrom, state.YearTo, state.PeerReviewOnlyToggle, state.ArxivCategories);

    internal static AppendixTableNames NamesFor(ReviewState? state)
    {
        int next = 2;
        string? extraction = null, appraisal = null, search = null, counts = null, seed = null;
        if (state?.Extractions is { Count: > 0 } extractions)
        {
            extraction = "Table A.2";
            if (extractions.Any(MethodsSectionWriter.ShowInAppraisalTable)) appraisal = "Table A.3";
            next += appraisal != null ? 2 : 1;
        }
        if (state?.SeedChaining is { Seeds.Count: > 0 }) seed = $"Table A.{next++}";
        if (state != null && SearchStrategy(state, "tab:A.0") is { Length: > 0 }) search = $"Table A.{next++}";
        if (state != null && SourceCounts.Latex(SourceCounts.From(state), "tab:A.0", EscapeLatexText) is { Length: > 0 }) counts = $"Table A.{next++}";
        return new AppendixTableNames(extraction, appraisal, search, $"A.{next}", counts, seed);
    }

    internal sealed record AppendixTableNames(string? Extraction, string? Appraisal, string? Search, string Next, string? Counts = null, string? Seed = null);
}
