using TraceableAI.Client;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The .NET client (clients/dotnet, issue #836) against the real app in the test host with the scripted fake model: a
/// whole review through its calls, and a cancel. The client is only given the test host's HttpClient; it makes no other call.
/// </summary>
[Collection(ApiCollection.Name)]
public class ClientFlowTests
{
    internal const string Key = "client-KEY-9c2b-traceable-test-do-not-store";

    internal static TraceableAiClient ClientFor(ApiTestHost host, string key = Key) =>
        new(new ApiKeys(key), http: host.CreateClient());

    internal static StartReviewRequest Request(string objective = "Map agent loop safety") => new()
    {
        Objective = objective,
        SearchWords = "agent loops",
        Inclusion = "Agent architecture",
        Exclusion = "Agronomy",
        Databases = new[] { "arxiv" },
        MaxResultsPerSource = 3,
        VisualSummary = "none",
    };

    private static readonly WaitOptions Quick = new() { PollInterval = ApiTestHost.PollInterval };

    [Fact]
    public async Task A_review_is_started_followed_and_read_through_the_client()
    {
        using var host = new ApiTestHost();
        using var client = ClientFor(host);

        var plan = await client.PlanAsync(Request());
        Assert.True(plan.CanStart);
        Assert.Empty(host.KeysSeenByModel); // a plan starts nothing and asks no model
        Assert.Null(plan.Matches);
        var counted = await client.PlanAsync(Request() with { CountMatches = true });
        Assert.NotEmpty(counted.Matches!.Strings);
        Assert.Contains("No model was asked", counted.Matches.Note);

        var started = await client.StartAsync(Request());
        Assert.NotEqual(Guid.Empty, started.Id);
        Assert.False(string.IsNullOrEmpty(started.EditKey));
        Assert.DoesNotContain(started.EditKey, started.ToString()); // a log line of the answer holds no edit key

        var seen = new List<string>();
        var status = await client.WaitUntilDoneAsync(started.Id, new WaitOptions { PollInterval = ApiTestHost.PollInterval, OnProgress = s => seen.Add(s.Stage) });
        await host.WaitForRunAsync(started.Id, TimeSpan.FromSeconds(30));
        Assert.Equal(ReviewStages.Complete, status.Stage);
        Assert.True(status.IsComplete);
        Assert.Equal(7, status.Step);
        Assert.Equal(ReviewStages.Complete, seen[^1]);
        Assert.True(status.Counts.Included > 0);
        Assert.True(status.Verdicts!.Checked > 0);
        Assert.NotNull(status.Downloads);

        var report = await client.GetReportAsync(started.Id);
        Assert.Equal(started.Id, report.Id);
        Assert.NotEmpty(report.Sections);
        Assert.NotEmpty(report.References);
        Assert.NotEmpty(report.Citations);
        Assert.Equal(status.Counts.Included, report.Prisma.Included);

        // The verdicts of the status are the tally of the citations.
        var citations = await client.GetCitationsAsync(started.Id);
        Assert.Equal(status.Verdicts.Checked, citations.Citations.Count);
        Assert.Equal(status.Verdicts.Supported, citations.Citations.Count(c => c.Verdict == CitationSupportChecker.Supported));

        var evidence = await client.GetEvidenceAsync(started.Id);
        Assert.NotEmpty(evidence.Studies);
        Assert.Contains(evidence.Studies.SelectMany(s => s.KeyFindings), v => v.QuoteVerified);

        // The model was only ever made with the caller's key.
        Assert.All(host.KeysSeenByModel, key => Assert.Equal(Key, key));
        Assert.DoesNotContain(Key, host.Logs.All);
    }

    [Fact]
    public async Task A_running_review_is_cancelled_with_its_edit_key_and_ends_as_cancelled()
    {
        using var gate = new ManualResetEventSlim(false);
        using var host = new ApiTestHost(gate: gate);
        using var client = ClientFor(host);
        try
        {
            var started = await client.StartAsync(Request());
            Assert.True(host.ModelEntered.Wait(TimeSpan.FromSeconds(30)));

            var early = await Assert.ThrowsAsync<TraceableAiException>(() => client.GetReportAsync(started.Id));
            Assert.Equal(409, early.Status);
            Assert.False(string.IsNullOrEmpty(early.Stage));

            var wrong = await Assert.ThrowsAsync<TraceableAiException>(() => client.CancelAsync(started.Id, "not-the-edit-key"));
            Assert.Equal(403, wrong.Status);
            Assert.True(host.Engine.IsRunActive(started.Id), "a refused cancel leaves the run alone");

            var cancelled = await client.CancelAsync(started.Id, started.EditKey, "Wrong question");
            Assert.Equal("Wrong question", cancelled.Reason);
            gate.Set();

            var status = await client.WaitUntilDoneAsync(started.Id, Quick);
            await host.WaitForRunAsync(started.Id, TimeSpan.FromSeconds(30));
            Assert.Equal(ReviewStages.Cancelled, status.Stage);
            Assert.True(status.IsFinished);

            var again = await Assert.ThrowsAsync<TraceableAiException>(() => client.CancelAsync(started.Id, started.EditKey));
            Assert.Equal(409, again.Status);
        }
        finally { gate.Set(); }
    }

    [Fact]
    public async Task Waiting_stops_when_the_caller_cancels_the_token()
    {
        using var gate = new ManualResetEventSlim(false);
        using var host = new ApiTestHost(gate: gate);
        using var client = ClientFor(host);
        var started = await client.StartAsync(Request());
        try
        {
            Assert.True(host.ModelEntered.Wait(TimeSpan.FromSeconds(30)));
            using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.WaitUntilDoneAsync(started.Id, Quick, stop.Token));
            Assert.True(host.Engine.IsRunActive(started.Id), "the review keeps running when its caller stops waiting");
            await client.CancelAsync(started.Id, started.EditKey);
        }
        finally { gate.Set(); }
        await host.WaitForRunAsync(started.Id, TimeSpan.FromSeconds(30));
    }
}
