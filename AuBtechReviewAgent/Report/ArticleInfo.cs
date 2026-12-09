using System.Globalization;

namespace AuBtechReviewAgent;

// The front page of a report, on screen and on paper (Components/Paper/ArticleFront.razor): the masthead, the facts of
// the article-info box, the abstract and the keywords, all taken from the run's files in code, with no model call. Each
// kind of review builds one (ForSystematic, MultivocalArticleInfo.For). It gives the printout a journal article's
// layout but no journal's identity: no publisher, journal, volume, issue or page range, and no DOI, because a run has
// none (the Zenodo DOI belongs to the tool, not to a paper it writes). The author is the tool, marked as an AI system
// and never a person; the byline note says who is responsible. No run is registered.
//
// Every number in the info box is the one the flow diagram and the citation check give; a line whose data the run does
// not have is left out, and so is a group with no lines. The retraction line comes only from the check's own file,
// never a guessed "none", and a study that could not be checked is not counted. A gallery copy outlives its run, so it
// offers no link into the run's files; the systematic review's Decision log button gives its whole ledger. Addresses
// are absolute, so a printed or saved copy still leads back to the site. The running header is printed as CSS
// paged-media margin boxes (Chrome 131 and later); the title comes from the model, so every character but a letter,
// digit or space is written as a CSS escape and nothing in it can end the string, rule or style element. The search
// log's times read "yyyy-MM-dd HH:mm:ss UTC". A living review (decision 0029) gives its title with the version, its
// series and guideline as a living review's, VersionStrip, the same line main.tex sets under the title, and as its
// included count the studies over all versions, the flow diagram's total.
public sealed record ArticleInfo
{
    public const string Author = "TraceableAI – artificial researcher";
    public const string AuthorNote = "An AI system; the person who planned the review is responsible for its use.";
    public const string NotPeerReviewed = "A literature review written and checked by TraceableAI. It has not been peer reviewed.";
    public const string Disclosure = "Preprint written by an AI system. Not peer reviewed. Every claim links to a verbatim quote in the source archive.";
    public const string Registration = "Not registered";

    public Guid RunId { get; init; }
    public string Title { get; init; } = "";
    public string Abstract { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? Series { get; init; }
    public string Guideline { get; init; } = "";
    public string? VersionStrip { get; init; }
    public DateTime? ProtocolWrittenUtc { get; init; }
    public DateTime? SearchedUtc { get; init; }
    public DateTime? CompletedUtc { get; init; }
    public string? AppVersion { get; init; }
    public IReadOnlyList<string> Models { get; init; } = Array.Empty<string>();
    public int Found { get; init; }
    public string FoundLabel { get; init; } = "records found";
    public int Included { get; init; }
    public string IncludedLabel { get; init; } = "studies included";
    public int? Screened { get; init; }
    public int? ReadInFull { get; init; }
    public VerdictTally? Citations { get; init; }
    public GallerySelfCheck? SelfCheck { get; init; }
    public int? ReviewsAmongIncluded { get; init; }
    public RetractionTally? Retractions { get; init; }
    public string ProtocolFingerprint { get; init; } = "";
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();
    public string ReportPath { get; init; } = "";
    public bool LinksToRun { get; init; } = true;
    public bool HasProtocol { get; init; }

    public string ArchivePath => $"api/workspace/{RunId}/archive";
    public string ProtocolPath => $"api/workspace/{RunId}/protocol.md";
    public string DecisionLogFile { get; init; } = WorkspaceDownloads.LedgerDownload;
    public string DecisionLogTitle { get; init; } = LedgerLogTitle;
    public string DecisionLogPath => $"api/workspace/{RunId}/{DecisionLogFile}";

    public const string LedgerLogTitle = "Every step of the run with its decision and the reason, as the JSON ledger";

    public string ShortTitle
    {
        get
        {
            string title = Title.Trim();
            int colon = title.IndexOf(':');
            if (colon >= 12) title = title[..colon].Trim();
            if (title.Length <= 60) return title;
            int cut = title.LastIndexOf(' ', 59);
            return (cut > 20 ? title[..cut] : title[..59]).TrimEnd(',', ';', ' ') + "…";
        }
    }

    public string ShortRunId => RunId.ToString("N")[..8];

    public string MastheadKind => string.IsNullOrWhiteSpace(Series) ? Kind : Series!;

    public string Version => ToolVersion.Number(AppVersion) is { Length: > 0 } v && v != "unknown" ? v : "";

    public string RunLabel => $"Run {ShortRunId}" + (Version.Length > 0 ? $" · v{Version}" : "");

    public DateTime? GeneratedUtc => CompletedUtc ?? SearchedUtc ?? ProtocolWrittenUtc;

    public string BylineNote =>
        "Software, not an author. The person who ran this review is responsible for its use. " +
        $"Model: {(Models.Count == 0 ? "not recorded" : string.Join(", ", Models))}. " +
        $"Cite as software: TraceableAI{(Version.Length > 0 ? " v" + Version : "")}.";

    public IReadOnlyList<AbstractPart> AbstractParagraphs => AbstractParts.Split(Abstract);

    public IReadOnlyList<(string Label, IReadOnlyList<string> Lines)> InfoGroups()
    {
        var groups = new List<(string, IReadOnlyList<string>)>();
        void Add(string label, params string?[] lines)
        {
            var kept = lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!).ToList();
            if (kept.Count > 0) groups.Add((label, kept));
        }
        Add("Article history",
            ProtocolWrittenUtc == null ? null : "Protocol fixed " + ShortDate(ProtocolWrittenUtc),
            SearchedUtc == null ? null : "Search run " + ShortDate(SearchedUtc),
            CompletedUtc == null ? null : "Report written " + ShortDate(CompletedUtc));
        Add("Records",
            $"{Count(Found)} identified",
            Screened is int screened ? $"{Count(screened)} screened" : null,
            $"{Count(Included)} included" + (ReviewsAmongIncluded is int reviews ? $" ({Count(reviews)} {(reviews == 1 ? "review" : "reviews")})" : ""),
            ReadInFull is int full && Included > 0 ? $"{Count(full)} of {Count(Included)} read in full" : null);
        Add("Checks",
            Citations is { Checked: > 0 } c ? $"Citations {Count(c.Supported)} of {Count(c.Checked)} supported" : null,
            SelfCheckLine(SelfCheck),
            Retractions?.Line);
        Add("Keywords", Keywords.ToArray());
        Add("Registration", Registration);
        return groups;
    }

    public static string? SelfCheckLine(GallerySelfCheck? check)
    {
        if (check == null) return null;
        int total = check.Passed + check.Notes + check.Faults;
        if (total == 0) return null;
        var rest = new List<string>();
        if (check.Notes > 0) rest.Add($"{Count(check.Notes)} {(check.Notes == 1 ? "note" : "notes")}");
        if (check.Faults > 0) rest.Add($"{Count(check.Faults)} {(check.Faults == 1 ? "fault" : "faults")}");
        return $"Self-check: {Count(check.Passed)} of {Count(total)} passed" + (rest.Count > 0 ? "; " + string.Join(", ", rest) : "");
    }

    internal static string Count(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    public static string ShortDate(DateTime? utc) =>
        utc is DateTime d ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "not recorded";

    public static string Date(DateTime? utc) =>
        utc is DateTime d ? d.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) : "not recorded";

    public string ToolLine => ToolVersion.Display(AppVersion) is var shown && shown != "unknown" ? "TraceableAI " + shown : "TraceableAI (version not recorded)";

    public string HowToCite(string baseUri)
    {
        string year = (CompletedUtc ?? SearchedUtc ?? ProtocolWrittenUtc)?.Year.ToString(CultureInfo.InvariantCulture) ?? "n.d.";
        string title = Title.Trim().TrimEnd('.');
        string version = ToolVersion.Number(AppVersion) is { Length: > 0 } v ? $" Version {v}." : "";
        return $"TraceableAI. ({year}). {title} [{Kind}, run {ShortRunId}; not peer reviewed].{version} {Absolute(baseUri, ReportPath)}";
    }

    public string RunningHeaderCss() =>
        "@media print { @page { @top-left { content: " + CssString(ShortTitle) + "; } @top-right { content: " +
        CssString("TraceableAI · run " + ShortRunId) + "; } } @page :first { @top-left { content: none; } @top-right { content: none; } } }";

    public static string CssString(string text)
    {
        var sb = new System.Text.StringBuilder("\"");
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.IsAscii && (char.IsAsciiLetterOrDigit((char)rune.Value) || rune.Value == ' ')) sb.Append((char)rune.Value);
            else sb.Append('\\').Append(rune.Value.ToString("X", CultureInfo.InvariantCulture)).Append(' ');
        }
        return sb.Append('"').ToString();
    }

    public static string Absolute(string baseUri, string path) => baseUri.TrimEnd('/') + "/" + path.TrimStart('/');

    private static int IncludedOf(ReviewState? state) =>
        state?.LivingUpdate != null ? PrismaFlowCounts.From(state).TotalIncluded : state?.Stats.Included ?? 0;

    public static ArticleInfo ForSystematic(Guid runId, ReviewState? state, PrismaReport report, string title, string @abstract, bool hasProtocol,
        VerdictTally? citations = null, string? galleryPath = null, GallerySelfCheck? selfCheck = null, int? reviewsAmongIncluded = null, RetractionTally? retractions = null)
    {
        var models = new[] { state?.RunSettings?.Model, state?.RunSettings?.FastModel, state?.RunSettings?.SecondScreenerModel }
            .Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!.Trim()).Distinct(StringComparer.Ordinal).ToList();
        string fingerprint = state?.ProtocolSha256 is { Length: > 0 } sha ? sha : (report.ProtocolHash ?? "").Trim();
        string? version = LivingPaperText.VersionOf(state);
        return new ArticleInfo
        {
            RunId = runId,
            Title = version != null ? LivingPaperText.Title(title, version) : title,
            Abstract = @abstract,
            Kind = SearchAdequacy.Kind(state),
            Series = version != null ? "Living systematic review" : "Systematic literature review",
            Guideline = version != null ? "PRISMA 2020 and PRISMA-LSR" : "PRISMA 2020",
            VersionStrip = version != null ? LivingPaperText.Strip(state!, version) : null,
            ProtocolWrittenUtc = state?.Timestamp,
            SearchedUtc = FirstSearch(state),
            CompletedUtc = state?.CompletedUtc,
            AppVersion = state?.RunSettings?.AppVersion,
            Models = models,
            Found = state?.Stats.TotalIdentified ?? 0,
            FoundLabel = "records found",
            Included = IncludedOf(state),
            IncludedLabel = IncludedOf(state) == 1 ? "study included" : "studies included",
            Screened = state == null ? null : PrismaFlowCounts.ScreenedByModel(state.Stats),
            ReadInFull = state?.Stats.FullTextRetrieved,
            Citations = citations,
            SelfCheck = selfCheck,
            ReviewsAmongIncluded = reviewsAmongIncluded,
            Retractions = retractions,
            ProtocolFingerprint = fingerprint == "not recorded" ? "" : fingerprint,
            Keywords = state == null ? Array.Empty<string>() : ArticleKeywords.From(state.SearchQuery,
                state.SearchPerspectives.Count > 0 ? state.SearchPerspectives : new List<string> { state.SearchQuery },
                state.ThematicSynthesis?.Themes.Select(t => t.Name)),
            ReportPath = galleryPath?.TrimStart('/') ?? $"spec-matrix/{runId}",
            LinksToRun = galleryPath == null,
            HasProtocol = hasProtocol,
        };
    }

    private static DateTime? FirstSearch(ReviewState? state)
    {
        var times = (state?.SearchLogs ?? new()).Select(l => DateTime.TryParse(l.Timestamp.Replace(" UTC", "", StringComparison.Ordinal),
                CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : (DateTime?)null)
            .Where(t => t != null).ToList();
        return times.Count > 0 ? times.Min() : null;
    }
}

public sealed record RetractionTally(int Checked, int Retracted, int Concerns, int Corrected)
{
    public static RetractionTally? From(RetractionCheckFile? file)
    {
        var done = file?.Studies.Where(s => s.Status != RetractionStatus.NotChecked).ToList();
        if (done == null || done.Count == 0) return null;
        return new(done.Count, done.Count(s => s.Status == RetractionStatus.Retracted), done.Count(s => s.Status == RetractionStatus.Concern),
            done.Count(s => s.Status == RetractionStatus.Corrected));
    }

    public string? Line
    {
        get
        {
            if (Checked <= 0) return null;
            var found = new List<string>();
            if (Retracted > 0) found.Add($"{ArticleInfo.Count(Retracted)} retracted");
            if (Concerns > 0) found.Add($"{ArticleInfo.Count(Concerns)} with an expression of concern");
            if (Corrected > 0) found.Add($"{ArticleInfo.Count(Corrected)} corrected");
            return found.Count == 0 ? $"Retractions: none in {ArticleInfo.Count(Checked)} checked" : $"Retractions: {string.Join(", ", found)}, of {ArticleInfo.Count(Checked)} checked";
        }
    }
}
