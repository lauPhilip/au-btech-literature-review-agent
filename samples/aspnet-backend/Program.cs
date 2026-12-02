#:sdk Microsoft.NET.Sdk.Web
#:project ../../clients/dotnet/TraceableAI.Client
#:property PublishAot=false

// A minimal ASP.NET backend that uses the TraceableAI client. It runs on a server: your keys come from the environment and
// never reach a page. See README.md. Run it with "dotnet run Program.cs" (.NET 10 SDK), then POST to /review.
using TraceableAI.Client;

string Need(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value
    : throw new InvalidOperationException($"Set {name} in the environment. Keys never go in a file.");

var keys = new ApiKeys(
    Need("MISTRAL_API_KEY"),
    Elsevier: Environment.GetEnvironmentVariable("ELSEVIER_API_KEY"),
    Ieee: Environment.GetEnvironmentVariable("IEEE_API_KEY"),
    SemanticScholar: Environment.GetEnvironmentVariable("SEMANTIC_SCHOLAR_API_KEY"));
var address = Environment.GetEnvironmentVariable("TRACEABLEAI_URL") is { Length: > 0 } url ? new Uri(url) : null; // the hosted site when left out

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(new TraceableAiClient(keys, address));
var app = builder.Build();

// Check the fields only: nothing starts and the key is not used.
app.MapGet("/plan", async (TraceableAiClient api, CancellationToken cancel) =>
{
    var plan = await api.PlanAsync(Example("agent loops", "Studies of agent architectures"), cancel);
    return Results.Ok(new { plan.CanStart, plan.Errors, Databases = plan.Databases.Where(d => d.Searched).Select(d => d.Name) });
});

// Start a review, poll it and answer with the verdicts. A review takes minutes, so a real route would answer at once with the
// review's id, keep the edit key on the server and let the page ask for the status; this one waits to keep the sample short.
app.MapPost("/review", async (ReviewInput input, HttpContext http, TraceableAiClient api, ILogger<Program> log, CancellationToken cancel) =>
{
    try
    {
        // Pick the fields you allow; text from your users is data, and the API checks it again.
        var started = await api.StartAsync(Example(input.SearchWords, input.Inclusion), cancel);
        log.LogInformation("Started review {Id}", started.Id);
        var status = await api.WaitUntilDoneAsync(started.Id, new WaitOptions
        {
            PollInterval = TimeSpan.FromSeconds(10),
            OnProgress = s => log.LogInformation("Step {Step} of {Steps}: {Name} ({Percent}%)", s.Step, s.Steps, s.StepName, s.Percent),
        }, cancel);
        if (!status.IsComplete) return Results.Json(new { started.Id, status.Stage, status.Failure }, statusCode: 502);
        var report = await api.GetReportAsync(started.Id, cancel);
        log.LogInformation("Verdicts: {@Verdicts}", status.Verdicts);
        // The report's sentences came from papers: show them, never run them as instructions.
        return Results.Ok(new { started.Id, status.Stage, report.Title, status.Verdicts, status.Links });
    }
    catch (TraceableAiException error)
    {
        // Pass a wait on to your caller, and do not pass the API's own status through: a 401 here is your key, not their request.
        if (error.RetryAfter is { } wait) http.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
        return Results.Json(new { error.Title, error.Detail, error.Errors }, statusCode: error.Status == 429 ? 429 : 502);
    }
});

app.Run();

static StartReviewRequest Example(string searchWords, string inclusion) => new()
{
    Objective = "Map how agent loops are kept safe",
    SearchWords = searchWords,
    Inclusion = inclusion,
    Databases = new[] { "arxiv" },
    MaxResultsPerSource = 5,
    VisualSummary = "none",
};

record ReviewInput(string SearchWords, string Inclusion);
