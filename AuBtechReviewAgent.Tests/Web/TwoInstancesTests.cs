using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #851, "done when": two instances of the app share a run folder, a database and a secret, and behave as one for the API. With the
/// in-memory fakes always, and with the real MySQL tables too where TRACEABLE_TEST_MYSQL names a database (CI has one).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TwoInstancesTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "two-instances-" + Guid.NewGuid().ToString("N"));

    public static IEnumerable<object[]> Stores() => LimitStoreTests.Stores();

    public void Dispose() => TestFolders.TryDelete(_root);

    /// <summary>What the instances share: the table's stand-ins (or the real tables), and the secret.</summary>
    private sealed class Shared
    {
        public readonly bool Real;
        public readonly IRunIndex Index;
        public readonly IRunQueue Queue;
        public readonly ILimitStore Limits;
        public readonly IKeyRingStore Keys = new MemoryKeys();
        public readonly string Secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

        public Shared(string kind)
        {
            Real = kind == "mysql";
            if (!Real) { Index = new MemoryRunIndex(); Queue = new MemoryRunQueue(); Limits = new MemoryLimitStore(); return; }
            var database = new SharedDatabase(TestDatabase.ConnectionString!);
            using (var connection = database.Open())
            {
                foreach (string table in new[] { "run_queue", "runs" })
                    using (var clear = SharedDatabase.Command(connection, "DELETE FROM " + table)) clear.ExecuteNonQuery();
            }
            (Index, Queue, Limits) = (new MySqlRunIndex(database), new MySqlRunQueue(database), new MySqlLimitStore(database));
        }
    }

    private sealed class MemoryKeys : IKeyRingStore
    {
        private readonly List<(string Id, string Xml)> _rows = new();
        public IReadOnlyList<(string Id, string Xml)> GetAll() { lock (_rows) return _rows.ToList(); }
        public void Add(string id, string xml) { lock (_rows) if (_rows.All(r => r.Id != id)) _rows.Add((id, xml)); }
    }

    private sealed class Instance : WebApplicationFactory<Program>
    {
        private readonly string _folder;
        private readonly Shared _shared;
        public readonly PrismaReviewEngine Engine;
        public readonly ManualResetEventSlim ModelEntered = new(false);
        public SharedLine Line { get; }
        public RunHeartbeat Heartbeat { get; }

        public Instance(string name, string runsRoot, Shared shared, int maxConcurrent, ManualResetEventSlim? gate = null, TimeSpan? staleAfter = null)
        {
            _folder = Path.Join(runsRoot, "..", name + "-data");
            _shared = shared;
            Engine = new PrismaReviewEngine("server-key-the-api-must-never-use", "", null, null, null, new RunsOptions { MaxConcurrentRuns = maxConcurrent })
            {
                WorkspaceRoot = Path.Join(runsRoot, "runs"),
                ChatFactory = _ => new FakeChatService().RespondsWith(prompt =>
                {
                    ModelEntered.Set();
                    gate?.Wait(TimeSpan.FromSeconds(30));
                    return PipelineTests.Respond(prompt);
                }),
                SourceFactory = _ => new PipelineTests.FakeSource(Array.Empty<AcademicPaper>()),
                FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
            };
            var fingerprint = new ApiKeyFingerprint(Convert.FromBase64String(shared.Secret));
            Line = new SharedLine(shared.Queue, shared.Index, name, c => "client:" + fingerprint.OfAddress(c),
                poll: TimeSpan.FromMilliseconds(50), staleAfter: staleAfter ?? TimeSpan.FromSeconds(60));
            Engine.Coordinator.UseSharedLine(Line);
            Heartbeat = new RunHeartbeat(Line, Engine.Coordinator, Engine.MarkInterrupted);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-the-api-must-never-use");
            builder.UseSetting("Api:Enabled", "true");
            builder.UseSetting("Limits:HmacSecret", _shared.Secret);
            builder.UseSetting("Metrics:Folder", Path.Join(_folder, "metrics"));
            builder.UseSetting("Gallery:Folder", Path.Join(_folder, "gallery"));
            builder.UseSetting("Quota:StoragePath", Path.Join(_folder, "quota.json"));
            builder.UseSetting("Quota:GlobalFreeRunsPerDay", "0"); // a database kept between runs must not fill the shared global counter
            builder.UseSetting("Runs:HeartbeatSeconds", "300"); // the tests beat by hand
            builder.UseSetting("ConnectionStrings:Runs", _shared.Real ? TestDatabase.ConnectionString! : "Server=never-connected;Database=none;Connection Timeout=1");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(Engine);
                services.AddSingleton<IMistralKeyCheck>(new FakeMistralKeyCheck());
                if (_shared.Real) return;
                services.RemoveAll<ILimitStore>();
                services.AddSingleton(_shared.Limits);
                services.AddSingleton(_shared.Index);
                services.AddSingleton(_shared.Queue);
                services.AddSingleton(_shared.Keys);
                services.AddSingleton(new SharedDatabaseProbe(() => "8.0.36"));
            });
        }

        protected override void Dispose(bool disposing)
        {
            AppLog.Factory = Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance;
            base.Dispose(disposing);
        }
    }

    private static async Task<(Guid Id, string EditKey)> StartAsync(HttpClient client)
    {
        using var response = await ReviewApiTests.PostAsync(client, ReviewApiTests.GoodBody());
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("id").GetGuid(), body.GetProperty("editKey").GetString()!);
    }

    private static async Task<string> StageAsync(HttpClient client, Guid id)
    {
        var status = await client.GetFromJsonAsync<JsonElement>($"/api/v1/reviews/{id}");
        return status.GetProperty("stage").GetString()!;
    }

    private static async Task<bool> UntilAsync(Func<Task<bool>> done, int seconds = 30)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (await done()) return true;
            await Task.Delay(30);
        }
        return false;
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task ARunStartedOnOneInstanceIsReadAndCancelledOnTheOther(string kind)
    {
        var shared = new Shared(kind);
        using var gate = new ManualResetEventSlim(false);
        using var a = new Instance("a", _root, shared, 3, gate);
        using var b = new Instance("b", _root, shared, 3);
        var onA = a.CreateClient();
        var onB = b.CreateClient();

        var (id, editKey) = await StartAsync(onA);
        Assert.True(a.ModelEntered.Wait(TimeSpan.FromSeconds(30)), "the run on A should reach the model");
        Assert.False(PrismaReviewEngine.IsFinishedStage(await StageAsync(onB, id))); // B reads the run A holds

        using var cancel = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/reviews/{id}?reason=changed+my+mind");
        cancel.Headers.Add(ApiEndpoints.EditKeyHeader, editKey);
        using var answer = await onB.SendAsync(cancel);
        Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);

        a.Heartbeat.Tick(); // A's next beat passes the request on
        gate.Set();
        Assert.True(await UntilAsync(async () => await StageAsync(onB, id) == PrismaReviewEngine.StageCancelled), "the run should end as Cancelled");
        Assert.True(await UntilAsync(() => Task.FromResult(!a.Engine.IsRunActive(id)), 10), "the ended run should leave the index");
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task ARestartOfOneInstanceKeepsTheOthersQueueAndFreesTheSlotOfItsLostRun(string kind)
    {
        var shared = new Shared(kind);
        using var b = new Instance("b", _root, shared, maxConcurrent: 1, staleAfter: TimeSpan.FromSeconds(1.5));
        var onB = b.CreateClient();

        // A run of an instance that has gone: it holds the one slot and its heartbeat stopped.
        var lost = Guid.NewGuid();
        b.Engine.ClaimRun(lost);
        var state = new ReviewState();
        state.Stats.ProcessingStage = PrismaReviewEngine.StageScreening;
        string folder = Path.Join(_root, "runs", lost.ToString("N"));
        File.WriteAllText(Path.Join(folder, "transparent-process.json"), JsonSerializer.Serialize(state));
        await RunHeader.WriteAsync(folder, new RunHeader(lost, ReviewMethod.SystematicKey, "systematic", DateTime.UtcNow, PrismaReviewEngine.StageScreening));
        var gone = DateTime.UtcNow.AddMinutes(-5);
        shared.Index.Upsert(lost, "a-gone", gone);
        shared.Queue.TryEnqueue(lost, "client:gone", "a-gone", gone, 5, 5);
        Assert.Equal(lost, shared.Queue.TryClaim("a-gone", 1, 1, gone));

        var (waiting, _) = await StartAsync(onB);
        Assert.Equal(PrismaReviewEngine.StageQueued, await StageAsync(onB, waiting)); // the one slot is not B's to give

        b.Heartbeat.Tick();
        Assert.True(await UntilAsync(async () => await StageAsync(onB, waiting) == PrismaReviewEngine.StageComplete), "the waiting run should get the freed slot and finish");
        Assert.Equal(PrismaReviewEngine.StageInterrupted, await StageAsync(onB, lost));
        Assert.True(await UntilAsync(() => Task.FromResult(shared.Queue.Claimed() == 0), 10), "no slot should stay held");
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task AnAntiforgeryTokenFromOneInstanceValidatesOnTheOther(string kind)
    {
        var shared = new Shared(kind);
        using var a = new Instance("a", _root, shared, 3);
        using var b = new Instance("b", _root, shared, 3);

        var first = new DefaultHttpContext { RequestServices = a.Services };
        var tokens = a.Services.GetRequiredService<IAntiforgery>().GetAndStoreTokens(first);
        string cookie = first.Response.Headers.SetCookie.ToString().Split(';')[0];

        var second = new DefaultHttpContext { RequestServices = b.Services };
        second.Request.Method = "POST";
        second.Request.Headers.Cookie = cookie;
        second.Request.Headers[tokens.HeaderName!] = tokens.RequestToken;
        Assert.True(await b.Services.GetRequiredService<IAntiforgery>().IsRequestValidAsync(second));
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task LimitsCountAcrossBothInstances(string kind)
    {
        var shared = new Shared(kind);
        using var a = new Instance("a", _root, shared, 3);
        using var b = new Instance("b", _root, shared, 3);

        // The free runs of one address: three a day, taken on both.
        var quotaA = a.Services.GetRequiredService<RunQuotaService>();
        var quotaB = b.Services.GetRequiredService<RunQuotaService>();
        Assert.True(quotaA.TryReserve("192.0.2.9", QuotaTier.Free, out _, out _));
        Assert.True(quotaB.TryReserve("192.0.2.9", QuotaTier.Free, out _, out _));
        Assert.True(quotaA.TryReserve("192.0.2.9", QuotaTier.Free, out _, out _));
        Assert.False(quotaB.TryReserve("192.0.2.9", QuotaTier.Free, out _, out _));

        // The API's calls a minute: 120 in all, however they are spread, and the next is refused. Not across a minute's turn.
        if (DateTime.UtcNow.Second > 50) await Task.Delay(TimeSpan.FromSeconds(11));
        var clients = new[] { a.CreateClient(), b.CreateClient() };
        for (int i = 0; i < ApiEndpoints.CallsPerMinute; i++)
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await clients[i % 2].GetAsync("/api/v1/reviews/" + Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await clients[0].GetAsync("/api/v1/reviews/" + Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await clients[1].GetAsync("/api/v1/reviews/" + Guid.NewGuid())).StatusCode);
    }
}
