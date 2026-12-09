using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The API tests start the whole app, and the app sets the shared AppLog.Factory, so they run on their own and
/// not next to other tests (whose log lines would land in the capture, and who would log into a disposed host).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ApiCollection
{
    public const string Name = "api";
}

/// <summary>
/// The real app in memory, with the engine swapped for one that uses the scripted fake model and fake sources in
/// a temporary folder. Every key the model is created with is kept, and every log line is captured.
/// </summary>
internal sealed class ApiTestHost : WebApplicationFactory<Program>
{
    public const string ServerKey = "server-key-that-the-api-must-never-use";

    private readonly bool? _enabled;
    private readonly string _environment;
    private readonly bool _throwingRoutes;
    private readonly string? _devToken;

    /// <summary>The message of the exception the throwing routes raise; it must never reach an answer or a log line.</summary>
    public const string ThrownSecret = "secret-message-of-a-thrown-exception";

    public string Root { get; } = Path.Join(Path.GetTempPath(), "api-" + Guid.NewGuid().ToString("N"));
    public ConcurrentQueue<string> KeysSeenByModel { get; } = new();
    public LogCapture Logs { get; } = new();
    public PrismaReviewEngine Engine { get; }

    /// <summary>Stands in for Mistral's answer about a key; no API test calls the network.</summary>
    public FakeModelKeyCheck KeyCheck { get; } = new();

    /// <summary>Set when the model is first asked; with a gate, the model then waits until the gate opens.</summary>
    public ManualResetEventSlim ModelEntered { get; } = new(false);

    /// <summary>Starts the app with the API switched on or off, in the given environment, with the fake model and sources.</summary>
    /// <param name="enabled">Api:Enabled, or null to leave the app's own default.</param>
    /// <param name="environment">The hosting environment, Development unless a test needs Production.</param>
    /// <param name="gate">When given, the model waits at its first call until the gate opens.</param>
    /// <param name="throwingRoutes">Adds the addresses /api/v1/reviews/{id}/boom, /mcp/boom and /boom, which throw as the last step of the pipeline.</param>
    /// <param name="rewriteAnswer">Changes the fake model's answer to a prompt (prompt, answer), such as to make it quote a paper's injected instruction.</param>
    /// <param name="papers">Papers the fake sources return besides their usual ones, such as an attack paper.</param>
    /// <param name="devToken">Quota:AdminToken, the server's developer token, or null for none.</param>
    /// <param name="serverSourceKey">The server's own Elsevier and IEEE key, or empty for none.</param>
    /// <param name="preview">Module or card keys shown as a preview, such as "living".</param>
    public ApiTestHost(bool? enabled = true, string environment = "Development", ManualResetEventSlim? gate = null, AcademicPaper[]? papers = null, bool throwingRoutes = false, Func<string, string, string>? rewriteAnswer = null, string? devToken = null, string serverSourceKey = "", string[]? preview = null)
    {
        _devToken = devToken;
        _throwingRoutes = throwingRoutes;
        _enabled = enabled;
        _environment = environment;
        Engine = new PrismaReviewEngine(ServerKey, serverSourceKey, serverSourceKey.Length > 0 ? serverSourceKey : null, null, null, new RunsOptions())
        {
            WorkspaceRoot = Root,
            Modules = new ReviewModulesOptions { Preview = (preview ?? Array.Empty<string>()).ToList() },
            LivingVersions = new LivingVersionStore(Path.Join(Root, "living")),
            ChatFactory = key =>
            {
                KeysSeenByModel.Enqueue(key);
                return new FakeChatService().RespondsWith(prompt =>
                {
                    ModelEntered.Set();
                    gate?.Wait(TimeSpan.FromSeconds(30));
                    string answer = PipelineTests.Respond(prompt);
                    return rewriteAnswer == null ? answer : rewriteAnswer(prompt, answer);
                });
            },
            SourceFactory = _ => new PipelineTests.FakeSource(papers ?? Array.Empty<AcademicPaper>()),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("MISTRAL_API_KEY", ServerKey);
        if (_enabled != null) builder.UseSetting("Api:Enabled", _enabled.Value ? "true" : "false");
        if (_devToken != null) builder.UseSetting("Quota:AdminToken", _devToken);
        builder.ConfigureLogging(logging =>
        {
            logging.AddProvider(Logs);
            logging.AddFilter<LogCapture>(null, LogLevel.Debug);
        });
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(Engine);
            services.AddSingleton<IModelKeyCheck>(KeyCheck);
            if (_throwingRoutes) services.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter>(new ThrowingRoutes());
        });
    }

    /// <summary>How long the tests wait between two looks at a run. The run is in memory, so a look is cheap.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    /// <summary>Waits until the run has finished and left the coordinator, so every file it writes is on disk.</summary>
    public async Task WaitForRunAsync(Guid runId, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (Engine.IsRunActive(runId) && DateTime.UtcNow < until) await Task.Delay(PollInterval);
    }

    /// <summary>Asks the API for the run's status until its stage is a finished one, then waits for the run to leave
    /// the coordinator; returns the last status.</summary>
    public async Task<JsonElement> WaitForFinishedStatusAsync(HttpClient client, Guid id)
    {
        JsonElement status;
        var until = DateTime.UtcNow.AddSeconds(90);
        while (true)
        {
            status = await client.GetFromJsonAsync<JsonElement>($"/api/v1/reviews/{id}");
            if (RunStages.IsFinishedStage(status.GetProperty("stage").GetString()) || DateTime.UtcNow >= until) break;
            await Task.Delay(PollInterval);
        }
        await WaitForRunAsync(id, TimeSpan.FromSeconds(30));
        return status;
    }

    /// <summary>Starts a review through the API with the given key and waits until it has finished; returns its id.</summary>
    public async Task<Guid> RunReviewAsync(HttpClient client, string key)
    {
        using var response = await ReviewApiTests.PostAsync(client, ReviewApiTests.GoodBody(), key);
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await WaitForFinishedStatusAsync(client, id);
        return id;
    }

    protected override void Dispose(bool disposing)
    {
        AppLog.Factory = NullLoggerFactory.Instance;
        base.Dispose(disposing);
        TestFolders.TryDelete(Root);
    }
}

/// <summary>Runs after the app's own pipeline, so an exception passes the same handlers as one thrown inside a route.</summary>
internal sealed class ThrowingRoutes : Microsoft.AspNetCore.Hosting.IStartupFilter
{
    public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) => app =>
    {
        next(app);
        app.Use((context, nextStep) =>
            context.Request.Path.Value?.EndsWith("/boom", StringComparison.Ordinal) == true
                ? throw new InvalidOperationException(ApiTestHost.ThrownSecret)
                : nextStep(context));
    };
}

/// <summary>Keeps every log line with its values, its exception and its scopes, so a test can search them.</summary>
internal sealed class LogCapture : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider? _scopes;
    public ConcurrentQueue<string> Lines { get; } = new();
    public string All => string.Join("\n", Lines);

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;
    public void Dispose() { }

    private sealed class Logger(LogCapture owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner._scopes?.Push(state);
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var line = new StringBuilder($"{logLevel} {category}: {formatter(state, exception)} {exception}");
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
                foreach (var value in values) line.Append(' ').Append(value.Key).Append('=').Append(value.Value);
            owner._scopes?.ForEachScope((scope, text) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                    foreach (var pair in pairs) text.Append(" scope:").Append(pair.Key).Append('=').Append(pair.Value);
                else text.Append(" scope=").Append(scope);
            }, line);
            owner.Lines.Enqueue(line.ToString());
        }
    }
}
