using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// A whole offline run with the reviewer's own extraction fields (#1028): the protocol lists them before the search, the
// extraction prompt asks for them, and extraction.json keeps them, "not reported" when the model gave no quote.
public class ExtractionFieldsRunTests : PipelineFeatureRun
{
    [Fact]
    public async Task TheFieldsAreInTheProtocolThePromptAndExtractionJson()
    {
        var chat = new FakeChatService().RespondsWith(PipelineTests.Respond);
        var runId = Guid.NewGuid();
        var fields = new[] { new ExtractionField("Setting", "where the study was done", new[] { "industrial", "laboratory" }, "RQ1") };

        await Engine(chat: chat).RunReviewAsync(runId, Request() with { ExtractionFields = fields });

        string folder = Path.Join(_root, runId.ToString("N"));
        Assert.Contains("- Extraction field set by the reviewer: Setting (where the study was done); values: industrial, laboratory; serves RQ1.",
            File.ReadAllText(Path.Join(folder, "protocol.md")));
        Assert.Contains(chat.Prompts, p => p.Contains("F1 Setting: where the study was done (one of: industrial, laboratory)"));
        string extraction = File.ReadAllText(Path.Join(folder, "extraction.json"));
        Assert.Contains("\"Fields\"", extraction);
        Assert.Contains("\"Name\": \"Setting\"", extraction);
    }
}
