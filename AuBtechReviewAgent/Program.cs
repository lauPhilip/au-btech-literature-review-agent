using AuBtechReviewAgent.Components;
using Microsoft.AspNetCore.HttpOverrides;

// Pages format numbers like the paper ("0.63", not the Danish server's "0,63"); see Web/SiteCulture.cs.
AuBtechReviewAgent.SiteCulture.Apply();

var builder = WebApplication.CreateBuilder(args);

// 0. LOGGING
// Log lines carry their scopes, so everything a run writes includes its RunId (see RunReviewAsync). On the
// server the console log is one JSON object per line with a UTC timestamp, which log tools can filter by run;
// in development it stays readable text.
if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddSimpleConsole(options => { options.IncludeScopes = true; options.SingleLine = true; options.TimestampFormat = "HH:mm:ss "; });
}
else
{
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    });
}

// 1. FORWARDED HEADERS CONFIGURATION
// X-Forwarded-For is only trusted from proxies listed in ReverseProxy:KnownProxies (default: none besides
// loopback). The old config cleared the trusted list, which meant any visitor could send their own
// X-Forwarded-For header and pick the IP address the run quota counts against.
// Under IIS in-process hosting (e.g. Simply.com) the real client IP arrives without any forwarded header,
// so nothing needs to be listed there. Only add entries if a separate proxy sits in front of the app.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
    {
        if (System.Net.IPAddress.TryParse(proxy, out var proxyAddress)) options.KnownProxies.Add(proxyAddress);
    }
});

// 2. RATE LIMITING AND OTHER LIMITS
// Every plain HTTP address counts per client address (Web/SiteRateLimits.cs); the API chains its own limiter after
// it. Runs start over the Blazor SignalR circuit, which HTTP rate limiting never sees: there the quota
// (RunQuotaService), the one fair line (RunCoordinator) and the per-address limits on costly actions (ActionLimiter) apply.
var siteLimits = builder.Configuration.GetSection("Site:Limits").Get<AuBtechReviewAgent.SiteLimitOptions>() ?? new AuBtechReviewAgent.SiteLimitOptions();
AuBtechReviewAgent.SiteRateLimits.AddSiteRateLimits(builder.Services, siteLimits);
builder.Services.AddSingleton(new AuBtechReviewAgent.ActionLimiter(builder.Configuration.GetSection("Site:ActionsPerHour").Get<Dictionary<string, int>>()));
AuBtechReviewAgent.SiteRateLimits.LimitRequestBodies(builder, siteLimits);

var quotaOptions = builder.Configuration.GetSection("Quota").Get<AuBtechReviewAgent.QuotaOptions>() ?? new AuBtechReviewAgent.QuotaOptions();
builder.Services.AddSingleton(quotaOptions); // read by the privacy page
// Limits:HmacSecret (optional) names the limit counters alike on every instance; a bad value stops the start here.
var limitSecret = AuBtechReviewAgent.LimitSecret.FromConfiguration(builder.Configuration);
// ConnectionStrings:Runs (optional) makes the counters shared by every instance (Web/SharedLimits.cs); unset, they stay in this instance.
AuBtechReviewAgent.SharedLimits.Add(builder.Services, builder.Configuration);
builder.Services.AddSingleton(sp => new AuBtechReviewAgent.RunQuotaService(
    quotaOptions, builder.Environment.IsDevelopment(), builder.Environment.ContentRootPath, hmacSecret: limitSecret, shared: sp.GetService<AuBtechReviewAgent.ILimitStore>()));
// The shared key ring, when DataProtection:KeyDirectory or ConnectionStrings:Runs is set (Web/KeyRing.cs).
AuBtechReviewAgent.KeyRing.Add(builder.Services, builder.Configuration);
builder.Services.AddHttpContextAccessor();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(AuBtechReviewAgent.SiteRateLimits.LimitCircuits)
    .AddHubOptions(AuBtechReviewAgent.SiteRateLimits.LimitHub);

builder.Services.AddScoped<AuBtechReviewAgent.UiStateContainer>();

// Language model: Mistral (default) or any OpenAI-compatible server, e.g. a local Ollama (see the Llm section).
var llmOptions = builder.Configuration.GetSection("Llm").Get<AuBtechReviewAgent.LlmOptions>() ?? new AuBtechReviewAgent.LlmOptions();
AuBtechReviewAgent.LlmJson.RetryAsEditDefault = llmOptions.RetryAsEdit;
// The shipped placeholder (YOUR_MISTRAL_API_KEY_PLACEHOLDER) and a value with nothing usable left after cleaning count as missing.
string mistralApiKey = AuBtechReviewAgent.SecurityUtility.ConfiguredServerKey(builder.Configuration["MISTRAL_API_KEY"]);
if (!llmOptions.IsOpenAICompatible && string.IsNullOrWhiteSpace(mistralApiKey))
    throw new InvalidOperationException("MISTRAL_API_KEY is missing. Set it with dotnet user-secrets, or set Llm:Provider to OpenAICompatible.");
// Optional keys: a placeholder means "not configured", so the source is skipped as when the key is missing.
string elsevierApiKey = AuBtechReviewAgent.SecurityUtility.ConfiguredServerKey(builder.Configuration["ELSEVIER_API_KEY"]);
string ieeeApiKey = AuBtechReviewAgent.SecurityUtility.ConfiguredServerKey(builder.Configuration["IEEE_API_KEY"]);
// Optional Semantic Scholar key (the open sources OpenAlex, Semantic Scholar and Crossref need no key).
var openSources = builder.Configuration.GetSection("OpenSources").Get<AuBtechReviewAgent.OpenSourcesOptions>() ?? new AuBtechReviewAgent.OpenSourcesOptions();
string scholarApiKey = openSources.SemanticScholarApiKey;

string? supportStatement = builder.Configuration["Report:SupportStatement"];

var runsOptions = builder.Configuration.GetSection("Runs").Get<AuBtechReviewAgent.RunsOptions>() ?? new AuBtechReviewAgent.RunsOptions();
builder.Services.AddSingleton(runsOptions);

var cacheOptions = builder.Configuration.GetSection("Cache").Get<AuBtechReviewAgent.CacheOptions>() ?? new AuBtechReviewAgent.CacheOptions();
var reviewCache = new AuBtechReviewAgent.ReviewCache(cacheOptions, builder.Environment.ContentRootPath);
builder.Services.AddSingleton(reviewCache);
builder.Services.AddSingleton(cacheOptions); // read by the privacy page

// Per-run quality metrics, kept in App_Data/metrics so they outlive the run folders (see the Metrics section).
var metricsOptions = builder.Configuration.GetSection("Metrics").Get<AuBtechReviewAgent.MetricsOptions>() ?? new AuBtechReviewAgent.MetricsOptions();
var metricsStore = new AuBtechReviewAgent.RunMetricsStore(metricsOptions, builder.Environment.ContentRootPath);
builder.Services.AddSingleton(metricsStore);

// The gallery of example reports, kept in App_Data/gallery by the owners' consent (see the Gallery section).
var galleryOptions = builder.Configuration.GetSection("Gallery").Get<AuBtechReviewAgent.GalleryOptions>() ?? new AuBtechReviewAgent.GalleryOptions();
builder.Services.AddSingleton(galleryOptions);
builder.Services.AddSingleton(sp => new AuBtechReviewAgent.GalleryStore(galleryOptions, builder.Environment.ContentRootPath, sp.GetRequiredService<AuBtechReviewAgent.RunStore>()));

// Thematic synthesis, dual coding and citation repair (see the Synthesis section).
var synthesisOptions = builder.Configuration.GetSection("Synthesis").Get<AuBtechReviewAgent.SynthesisOptions>() ?? new AuBtechReviewAgent.SynthesisOptions();

var reviewEngine = new AuBtechReviewAgent.PrismaReviewEngine(mistralApiKey, elsevierApiKey, ieeeApiKey, scholarApiKey, supportStatement, runsOptions)
{
    OpenSources = openSources,
    Llm = llmOptions,
    Cache = reviewCache,
    Synthesis = synthesisOptions,
    MetricsStore = metricsStore,
};
builder.Services.AddSingleton(reviewEngine);
builder.Services.AddSingleton(reviewEngine.Store); // the run folders, shared by every kind of review
// The seed step of the formal pool is named in the protocol with the server's settings, as in the systematic review.
var multivocalPlanner = new AuBtechReviewAgent.MultivocalPlanner(reviewEngine.Store)
{
    SeedStudies = Math.Clamp(openSources.SeedStudies, 0, 50),
    SeedChainingPerDirection = Math.Clamp(openSources.SeedChainingPerDirection, 1, AuBtechReviewAgent.CitationSeeds.PoolPerDirection),
    ScreeningModel = llmOptions.ModelFor("screening"),
    SecondScreenerModel = llmOptions.HasSecondScreenerModel ? llmOptions.SecondScreenerModel.Trim() : "",
};
builder.Services.AddSingleton(multivocalPlanner); // multivocal planning (preview)
var multivocalSearcher = new AuBtechReviewAgent.MultivocalSearcher(reviewEngine.Store, multivocalPlanner, key => AuBtechReviewAgent.GreySourceCatalog.Create(key, openSources.ContactEmail),
    reviewEngine.CreateServerSource); // the formal pool: the systematic review's databases, with the server's keys
builder.Services.AddSingleton(multivocalSearcher); // multivocal grey searches (preview)
// Inside a run started by the runner, the steps use the run's recording service, so their calls land in llm-calls.json.
// As in the systematic review, the screenings and citation checks go to Llm:FastModel when one is set, and the second
// screening to Llm:SecondScreenerModel when one is set (#792): the protocol, the method and the statement on AI use then
// say that the two screenings are two models.
var multivocalLlm = llmOptions;
var multivocalChat = () => (Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService?)AuBtechReviewAgent.LlmRecording.Current
    ?? AuBtechReviewAgent.LlmFactory.CreateForReview(multivocalLlm, mistralApiKey, runsOptions.MaxConcurrentRuns);
var multivocalScreener = new AuBtechReviewAgent.MultivocalScreener(reviewEngine.Store, multivocalPlanner, multivocalSearcher,
    multivocalChat, reviewEngine.Cache, multivocalLlm.ModelFor("screening"), multivocalLlm.ParallelismFor("screening"), multivocalLlm.ModelFor)
{
    // The formal pool's seed step: the most-cited included academic sources built out through OpenAlex, as in the systematic review.
    CitationGraph = () => new AuBtechReviewAgent.OpenAlexSource(openSources.ContactEmail, openSources.OpenAlexApiKey),
    SeedStudies = multivocalPlanner.SeedStudies,
    SeedChainingPerDirection = multivocalPlanner.SeedChainingPerDirection,
};
builder.Services.AddSingleton(multivocalScreener); // grey screening (preview)
var multivocalPages = new AuBtechReviewAgent.MultivocalPages(reviewEngine.Store, multivocalSearcher, new AuBtechReviewAgent.PageFetcher(),
    (paper, folder) => AuBtechReviewAgent.DocumentRAGUtility.IngestAndChunkPaperAsync(paper, folder, openSources.ContactEmail)); // a formal source's open full text
builder.Services.AddSingleton(multivocalPages); // page snapshots (preview)
var multivocalQuality = new AuBtechReviewAgent.MultivocalQualityAssessor(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalScreener,
    multivocalPages, multivocalChat, reviewEngine.Cache, llmOptions.Model, llmOptions.QualityParallelism);
builder.Services.AddSingleton(multivocalQuality); // grey quality checklist (preview)
var multivocalMapper = new AuBtechReviewAgent.MultivocalMapper(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalQuality,
    multivocalChat, llmOptions.Model);
builder.Services.AddSingleton(multivocalMapper); // systematic map (preview)
var multivocalExtractor = new AuBtechReviewAgent.MultivocalExtractor(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalQuality,
    multivocalMapper, multivocalPages, multivocalChat, reviewEngine.Cache, llmOptions.Model, llmOptions.QualityParallelism);
builder.Services.AddSingleton(multivocalExtractor); // extraction (preview)
var multivocalSynthesiser = new AuBtechReviewAgent.MultivocalSynthesiser(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalQuality,
    multivocalMapper, multivocalExtractor, multivocalPages, multivocalChat, llmOptions.Model, reviewEngine.Cache);
builder.Services.AddSingleton(multivocalSynthesiser); // synthesis (preview)
var multivocalReporter = new AuBtechReviewAgent.MultivocalReporter(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalScreener, multivocalPages,
    multivocalQuality, multivocalMapper, multivocalExtractor, multivocalSynthesiser);
builder.Services.AddSingleton(multivocalReporter); // report, written in code (preview)
var multivocalWriter = new AuBtechReviewAgent.MultivocalWriter(reviewEngine.Store, multivocalReporter, multivocalPages, multivocalChat,
    llmOptions.Model, llmOptions.QualityParallelism, reviewEngine.Cache, metricsStore, llmOptions.ModelFor("citation-check"));
builder.Services.AddSingleton(multivocalWriter); // writing and checking the paper (preview)
var multivocalRunner = new AuBtechReviewAgent.MultivocalRunner(reviewEngine.Store, multivocalSearcher, multivocalScreener, multivocalQuality,
    multivocalMapper, multivocalExtractor, multivocalSynthesiser, multivocalPages, multivocalWriter,
    () => AuBtechReviewAgent.LlmFactory.CreateForReview(multivocalLlm, mistralApiKey, runsOptions.MaxConcurrentRuns), llmOptions.Model)
    {
        Coordinator = reviewEngine.Coordinator, // one line for every kind of review
        // The formal pool's references are completed as the systematic review's are.
        ReferenceLookup = AuBtechReviewAgent.PrismaReviewEngine.DefaultReferenceLookup,
        ReferenceContact = openSources,
    };
builder.Services.AddSingleton(multivocalRunner); // runs the steps one after another (preview)
reviewEngine.AddCanceller(multivocalRunner.Cancel); // so CancelRun reaches grey literature runs too
// Modules shown as a preview while they are being built (Development only; see ReviewModulesOptions).
builder.Services.AddSingleton(AuBtechReviewAgent.ReviewModulesOptions.From(builder.Configuration, builder.Environment.IsDevelopment()));

builder.Services.AddHostedService<AuBtechReviewAgent.SessionCleanupWorker>();
AuBtechReviewAgent.SharedRuns.Add(builder.Services, builder.Configuration); // the shared line, index and heartbeat when ConnectionStrings:Runs is set
AuBtechReviewAgent.LoadBalancerHealth.Add(builder.Services, builder.Configuration); // /health/live, /health/ready and the wait for runs on shutdown
// The REST API and the MCP server: off in production until Api:Enabled is set (Api/README.md).
bool apiEnabled = builder.Configuration.GetValue("Api:Enabled", builder.Environment.IsDevelopment());
AuBtechReviewAgent.ApiEndpoints.AddMistralKeyCheck(builder.Services); // the start form asks Mistral about a typed key too (issue #983)
if (apiEnabled) AuBtechReviewAgent.ApiEndpoints.AddReviewApi(builder.Services);
AuBtechReviewAgent.EmbedSetup.AddEmbed(builder.Services, builder.Configuration, apiEnabled); // the review widget other sites may frame (off until Embed:AllowedOrigins lists a site)
AuBtechReviewAgent.ApiSwitch.Register(builder.Services, apiEnabled); // the page at /docs/api follows the switch

AuBtechReviewAgent.ResponseCompressionSetup.AddTextCompression(builder.Services);

var app = builder.Build();

// Classes that are not created by dependency injection (engine, sources, cache) log through AppLog.
AuBtechReviewAgent.AppLog.Factory = app.Services.GetRequiredService<ILoggerFactory>();
var startupLog = AuBtechReviewAgent.AppLog.For("Startup");
startupLog.LogInformation("Language model: {Model}", llmOptions.DisplayName);
if (string.IsNullOrWhiteSpace(openSources.ContactEmail))
    startupLog.LogWarning("OpenSources:ContactEmail is not set. OpenAlex, Crossref and Unpaywall ask for a contact e-mail; Unpaywall does not work without one.");

// Runs do not survive a restart (IIS recycles the app pool when idle and on a schedule). Mark any run that
// was cut off as "Interrupted" so its link shows what happened instead of a spinner that never stops.
AuBtechReviewAgent.SharedRuns.Attach(app.Services, reviewEngine, app.Configuration);
int interrupted = reviewEngine.MarkInterruptedRuns();
if (interrupted > 0) startupLog.LogInformation("Marked {Count} unfinished run(s) as interrupted.", interrupted);

// Apply Forwarded Headers immediately before evaluating redirection paths
app.UseForwardedHeaders();

// Content-Security-Policy and other security headers on every response (see SecurityHeaders).
bool isDevelopment = app.Environment.IsDevelopment();
var embedOptions = app.Services.GetRequiredService<AuBtechReviewAgent.EmbedOptions>(); // read here, so a bad entry is logged at startup
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        AuBtechReviewAgent.SecurityHeaders.Apply(context.Response.Headers, isDevelopment, context.Request.Path, embedOptions);
        // A run's own pages and downloads stay out of search results (see SiteSeo).
        if (AuBtechReviewAgent.SiteSeo.IsNoIndexPath(context.Request.Path.Value))
            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Task.CompletedTask;
    });
    await next();
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error/500", createScopeForErrors: true);
    app.UseHsts();
}
// An error status with no body is shown to a browser as a page for that status (issue #798, Web/ErrorPages.cs).
AuBtechReviewAgent.ErrorPages.Use(app);

app.UseHttpsRedirection();
AuBtechReviewAgent.EmbedSetup.UseEmbed(app);
// Text data is compressed as it is sent; static files come pre-compressed from MapStaticAssets, which serves all of
// wwwroot (UseStaticFiles before it answered first, without the compressed copies). See ResponseCompressionSetup.
AuBtechReviewAgent.ResponseCompressionSetup.UseTextCompression(app);
app.UseAntiforgery();
app.MapStaticAssets();

app.UseRateLimiter();
AuBtechReviewAgent.SiteRateLimits.UseRequestBodyLimit(app, siteLimits);

// The run downloads, with Last-Modified, an ETag and the kept archive of a finished run (Web/WorkspaceDownloads.cs).
AuBtechReviewAgent.WorkspaceDownloads.MapWorkspaceDownloads(app, reviewEngine, multivocalWriter, multivocalReporter);
// The engine from the services, which is reviewEngine itself, so a test host that registers its own engine reaches its runs.
AuBtechReviewAgent.DepositDownload.MapDepositDownload(app, app.Services.GetRequiredService<AuBtechReviewAgent.PrismaReviewEngine>(), multivocalWriter);

// The Metrics page's figures as CSV and JSON, for papers about the tool (Web/MetricsDownloads.cs).
AuBtechReviewAgent.MetricsDownloads.MapMetricsDownloads(app, metricsStore, app.Services.GetRequiredService<AuBtechReviewAgent.ReviewModulesOptions>(), metricsOptions.Prices);

// For search engines: which pages to crawl, and the list of public pages (see SiteSeo).
var siteConfiguration = app.Configuration;
app.MapGet("/robots.txt", (HttpRequest request) =>
    Results.Text(AuBtechReviewAgent.SiteSeo.RobotsTxt(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request)), "text/plain; charset=utf-8"));
// What the site is and which pages matter, for answer engines and agents (issue #610); the API lines follow the switch.
app.MapGet("/llms.txt", (HttpRequest request) =>
    Results.Text(AuBtechReviewAgent.LlmsTxt.Build(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request), apiEnabled), "text/plain; charset=utf-8"));
var siteBuilt = AuBtechReviewAgent.SiteSeo.BuildDate();
app.MapGet("/sitemap.xml", (HttpRequest request, AuBtechReviewAgent.GalleryStore gallery, AuBtechReviewAgent.ReviewModulesOptions modules) =>
    Results.Text(AuBtechReviewAgent.SiteSeo.SitemapXml(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request), siteBuilt,
        AuBtechReviewAgent.GalleryCard.SitemapPages(gallery, modules).Concat(AuBtechReviewAgent.WikiDocs.SitemapPages)), "application/xml; charset=utf-8"));
// For uptime monitoring: storage, model configuration and how the databases have been answering (SiteHealth).
bool serverModelKey = !string.IsNullOrWhiteSpace(mistralApiKey) && !mistralApiKey.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase);
app.MapGet("/health", () =>
{
    var report = AuBtechReviewAgent.SiteHealth.Build(reviewEngine, serverModelKey, DateTime.UtcNow, multivocalRunner.ActiveRunCount);
    return Results.Json(report, statusCode: report.Status == "unhealthy" ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK);
});

AuBtechReviewAgent.LoadBalancerHealth.Map(app);

// Where to report a vulnerability (RFC 9116); see SECURITY.md.
app.MapGet("/.well-known/security.txt", (HttpRequest request) =>
    Results.Text(AuBtechReviewAgent.SiteSeo.SecurityTxt(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request), DateTime.UtcNow), "text/plain; charset=utf-8"));

if (apiEnabled) AuBtechReviewAgent.ApiEndpoints.MapReviewApi(app); else AuBtechReviewAgent.ApiEndpoints.HideReviewApi(app);
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
