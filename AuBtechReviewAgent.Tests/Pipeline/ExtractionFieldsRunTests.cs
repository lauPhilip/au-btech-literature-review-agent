using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// A whole offline run with the reviewer's own extraction fields (#1028): the protocol lists them before the search, the
// extraction prompt asks for them, and extraction.json keeps them. Table A.2
// shows them in a row under the study's own: "not reported" with a dagger when the model's quote is not in the paper.
// A study with no reported finding reads "not reported" in Table A.2, never "(1) not reported" (#1167).
public class ExtractionFieldsRunTests : PipelineFeatureRun
{
    [Fact]
    public async Task TheFieldsAreInTheProtocolThePromptAndExtractionJson()
    {
        const string Unfound = "\"fields\":{\"F1\":{\"value\":\"industrial\",\"quote\":\"The study ran in a steel plant in Aarhus.\"}},";
        var chat = new FakeChatService().RespondsWith(p => p.Contains("F1 Setting") ? PipelineTests.Respond(p).Replace("\"limitations\":", Unfound + "\"limitations\":") : PipelineTests.Respond(p));
        var engine = Engine(chat: chat);
        var runId = Guid.NewGuid();
        var fields = new[] { new ExtractionField("Setting", "where the study was done", new[] { "industrial", "laboratory" }, "RQ1") };

        await engine.RunReviewAsync(runId, Request() with { ExtractionFields = fields });

        string folder = Path.Join(_root, runId.ToString("N"));
        Assert.Contains("- Extraction field set by the reviewer: Setting (where the study was done); values: industrial, laboratory; serves RQ1.",
            File.ReadAllText(Path.Join(folder, "protocol.md")));
        Assert.Contains(chat.Prompts, p => p.Contains("F1 Setting: where the study was done (one of: industrial, laboratory)"));
        string extraction = File.ReadAllText(Path.Join(folder, "extraction.json"));
        Assert.Contains("\"Fields\"", extraction);
        Assert.Contains("\"Name\": \"Setting\"", extraction);
        Assert.Contains("The study ran in a steel plant in Aarhus.", extraction);

        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(engine.GenerateWorkspaceArchiveFromDisk(runId)));
        using var reader = new StreamReader(archive.GetEntry("main.tex")!.Open());
        string tex = reader.ReadToEnd();
        Assert.Contains(@" & \multicolumn{4}{>{\raggedright\arraybackslash}p{0.88\textwidth}}{\textit{Setting}: not reported$^{\dagger}$} \\ \addlinespace", tex);
        Assert.Contains(@"$^{\dagger}$ The supporting quote given by the model was not found", tex);
        Assert.Contains("Setting: 2 not reported.", tex);
    }

    [Fact]
    public async Task AStudyWithNoReportedFindingSaysSoOnceInTableA2()
    {
        const string Found = "\"keyFindings\":[{\"value\":\"Loops recover from faults\",\"quote\":\"Agent loops recover from faults through supervisor checks.\"}]";
        const string None = "\"keyFindings\":[{\"value\":\"not reported\",\"quote\":\"\"},{\"value\":\"\",\"quote\":\"\"}]";
        var chat = new FakeChatService().RespondsWith(p => PipelineTests.Respond(p).Replace(Found, None));
        var engine = Engine(chat: chat);
        var runId = Guid.NewGuid();

        await engine.RunReviewAsync(runId, Request());

        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(engine.GenerateWorkspaceArchiveFromDisk(runId)));
        using var reader = new StreamReader(archive.GetEntry("main.tex")!.Open());
        string tex = reader.ReadToEnd();
        int a2 = tex.IndexOf(@"\label{tab:A.2}", StringComparison.Ordinal);
        string table = tex[a2..tex.IndexOf(@"\end{tabularx}", a2, StringComparison.Ordinal)];
        Assert.Contains(@"& not reported & not reported \\ \addlinespace", table);
        Assert.DoesNotContain("(1) not reported", table);
    }
}
