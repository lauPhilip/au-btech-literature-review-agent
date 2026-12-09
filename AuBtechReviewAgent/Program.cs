// The app's start-up: its services, middleware and the addresses it maps outside the Razor pages. Pages format numbers
// like the paper ("0.63", not the Danish server's "0,63"; Web/SiteCulture.cs). Log lines carry their scopes, so
// everything a run writes includes its RunId; on the server the console log is one JSON object per line with a UTC
// timestamp, in development readable text. Classes not created by dependency injection (engine, sources, cache) log
// through AppLog.
//
// X-Forwarded-For is trusted only from the proxies in ReverseProxy:KnownProxies (none besides loopback by default), so
// a visitor cannot pick the IP address the run quota counts against; under IIS in-process hosting (e.g. Simply.com) the
// real client IP arrives without a forwarded header, so entries are only needed when a separate proxy sits in front,
// and the forwarded headers are applied before any redirect is evaluated. Every plain HTTP address is rate-limited per
// client address (Web/SiteRateLimits.cs), and the API chains its own limiter after it. Runs start over the Blazor
// SignalR circuit, which HTTP rate limiting never sees: there the quota (RunQuotaService), the one fair line
// (RunCoordinator) and the per-address limits on costly actions (ActionLimiter) apply. Limits:HmacSecret (optional)
// names the limit counters alike on every instance, and a bad value stops the start; ConnectionStrings:Runs makes the
// counters, the line, the run index and the heartbeat shared by every instance (Web/SharedLimits.cs, SharedRuns), and
// with DataProtection:KeyDirectory sets the shared key ring (Web/KeyRing.cs). The quota and cache options are
// registered for the privacy page.
//
// The language model is Mistral (default), OpenAI, Gemini (#1120: the server key is the provider profile's KeySetting,
// e.g. OPENAI_API_KEY) or any OpenAI-compatible server, such as a local Ollama. The keys of the other hosted providers,
// when set, go to the engine as ServerModelKeys, for developer-token runs only (#1366). The shipped
// placeholder key, and a value with nothing usable left after cleaning, count as missing; for an optional source key a
// placeholder means the source is skipped. OpenAlex, Semantic Scholar and Crossref need no key. Metrics, the gallery
// and the list of living review versions (decision 0029) are kept in App_Data so they outlive the run folders, the
// gallery by the owners' consent.
//
// The multivocal steps (planning, searches, screening, page snapshots, quality, map, extraction, synthesis, report and
// paper) are registered as a preview, with the run folders and the one line shared with the systematic review, and
// CancelRun reaches their runs too. Inside a run started by the runner, the steps use the run's recording service, so
// their calls land in llm-calls.json; in Development the runner keeps every model answer in llm-answers.json.gz, for
// replay (#1367). As in the systematic review, screenings and citation checks go to Llm:FastModel
// and the second screening to Llm:SecondScreenerModel when set (#792), so the protocol, the method and the statement on
// AI use say the two screenings are two models. The formal pool uses the systematic review's databases with the
// server's keys, its seed step (the most-cited included academic sources built out through OpenAlex) is named in the
// protocol with the server's settings, a formal source's open full text is fetched as there, and its references are
// completed as the systematic review's are. Modules being built are shown as a preview in Development only
// (ReviewModulesOptions). The REST API and the MCP server are off in production until Api:Enabled is set
// (Api/README.md), and the page at /docs/api follows that switch; the start form asks Mistral about a typed key (#983);
// the embeddable review widget is off until Embed:AllowedOrigins lists a site, and a bad entry is logged at start-up.
//
// Runs do not survive a restart (IIS recycles the app pool), so a run that was cut off is marked "Interrupted" and its
// link shows what happened instead of a spinner that never stops. Every response carries the Content-Security-Policy
// and the other security headers (SecurityHeaders), and a run's own pages and downloads stay out of search results
// (SiteSeo). An error status with no body is shown to a browser as a page for that status (#798, Web/ErrorPages.cs).
// Text is compressed as it is sent, and static files come pre-compressed from MapStaticAssets, which serves all of
// wwwroot (ResponseCompressionSetup). The run downloads (Web/WorkspaceDownloads.cs) carry Last-Modified, an ETag and
// the kept archive of a finished run; the deposit download takes the engine from the services, so a test host that
// registers its own engine reaches its runs. The Metrics page's figures are served as CSV and JSON
// (Web/MetricsDownloads.cs). robots.txt and the sitemap are for search engines, llms.txt says what the site is for
// answer engines and agents (#610) with API lines that follow the switch, /health is for uptime monitoring
// (SiteHealth), /health/live and /health/ready are for the load balancer, and security.txt says where to report a
// vulnerability (RFC 9116, SECURITY.md).

using AuBtechReviewAgent.Components;
using Microsoft.AspNetCore.HttpOverrides;

AuBtechReviewAgent.SiteCulture.Apply();

var builder = WebApplication.CreateBuilder(args);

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

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
    {
        if (System.Net.IPAddress.TryParse(proxy, out var proxyAddress)) options.KnownProxies.Add(proxyAddress);
    }
});

var siteLimits = builder.Configuration.GetSection("Site:Limits").Get<AuBtechReviewAgent.SiteLimitOptions>() ?? new AuBtechReviewAgent.SiteLimitOptions();
AuBtechReviewAgent.SiteRateLimits.AddSiteRateLimits(builder.Services, siteLimits);
builder.Services.AddSingleton(new AuBtechReviewAgent.ActionLimiter(builder.Configuration.GetSection("Site:ActionsPerHour").Get<Dictionary<string, int>>()));
AuBtechReviewAgent.SiteRateLimits.LimitRequestBodies(builder, siteLimits);

var quotaOptions = builder.Configuration.GetSection("Quota").Get<AuBtechReviewAgent.QuotaOptions>() ?? new AuBtechReviewAgent.QuotaOptions();
builder.Services.AddSingleton(quotaOptions);
var limitSecret = AuBtechReviewAgent.LimitSecret.FromConfiguration(builder.Configuration);
AuBtechReviewAgent.SharedLimits.Add(builder.Services, builder.Configuration);
builder.Services.AddSingleton(sp => new AuBtechReviewAgent.RunQuotaService(
    quotaOptions, builder.Environment.IsDevelopment(), builder.Environment.ContentRootPath, hmacSecret: limitSecret, shared: sp.GetService<AuBtechReviewAgent.ILimitStore>()));
AuBtechReviewAgent.KeyRing.Add(builder.Services, builder.Configuration);
builder.Services.AddHttpContextAccessor();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(AuBtechReviewAgent.SiteRateLimits.LimitCircuits)
    .AddHubOptions(AuBtechReviewAgent.SiteRateLimits.LimitHub);

builder.Services.AddScoped<AuBtechReviewAgent.UiStateContainer>();

var llmOptions = (builder.Configuration.GetSection("Llm").Get<AuBtechReviewAgent.LlmOptions>() ?? new AuBtechReviewAgent.LlmOptions()).WithProviderDefaults();
llmOptions.CheckProvider();
AuBtechReviewAgent.LlmJson.RetryAsEditDefault = llmOptions.RetryAsEdit;
var stageEffortWarnings = llmOptions.CheckStageReasoningEffort();
string serverKeyName = llmOptions.ProviderProfile.KeySetting;
string modelApiKey = serverKeyName.Length == 0 ? "" : AuBtechReviewAgent.KeyCleaner.ConfiguredServerKey(builder.Configuration[serverKeyName]);
if (!llmOptions.IsOpenAICompatible && string.IsNullOrWhiteSpace(modelApiKey))
    throw new InvalidOperationException($"{serverKeyName} is missing. Set it with dotnet user-secrets, or set Llm:Provider to OpenAICompatible.");
var serverModelKeys = AuBtechReviewAgent.ModelProvider.All.Where(p => p.IsHosted && p != llmOptions.ProviderProfile)
    .Select(p => (p.Name, Key: AuBtechReviewAgent.KeyCleaner.ConfiguredServerKey(builder.Configuration[p.KeySetting])))
    .Where(p => p.Key.Length > 0).ToDictionary(p => p.Name, p => p.Key);
string elsevierApiKey = AuBtechReviewAgent.KeyCleaner.ConfiguredServerKey(builder.Configuration["ELSEVIER_API_KEY"]);
string ieeeApiKey = AuBtechReviewAgent.KeyCleaner.ConfiguredServerKey(builder.Configuration["IEEE_API_KEY"]);
var openSources = builder.Configuration.GetSection("OpenSources").Get<AuBtechReviewAgent.OpenSourcesOptions>() ?? new AuBtechReviewAgent.OpenSourcesOptions();
string scholarApiKey = openSources.SemanticScholarApiKey;

string? supportStatement = builder.Configuration["Report:SupportStatement"];

var runsOptions = builder.Configuration.GetSection("Runs").Get<AuBtechReviewAgent.RunsOptions>() ?? new AuBtechReviewAgent.RunsOptions();
builder.Services.AddSingleton(runsOptions);

var cacheOptions = builder.Configuration.GetSection("Cache").Get<AuBtechReviewAgent.CacheOptions>() ?? new AuBtechReviewAgent.CacheOptions();
var reviewCache = new AuBtechReviewAgent.ReviewCache(cacheOptions, builder.Environment.ContentRootPath);
builder.Services.AddSingleton(reviewCache);
builder.Services.AddSingleton(cacheOptions);

var metricsOptions = builder.Configuration.GetSection("Metrics").Get<AuBtechReviewAgent.MetricsOptions>() ?? new AuBtechReviewAgent.MetricsOptions();
var metricsStore = new AuBtechReviewAgent.RunMetricsStore(metricsOptions, builder.Environment.ContentRootPath);
builder.Services.AddSingleton(metricsStore);

var galleryOptions = builder.Configuration.GetSection("Gallery").Get<AuBtechReviewAgent.GalleryOptions>() ?? new AuBtechReviewAgent.GalleryOptions();
builder.Services.AddSingleton(galleryOptions);
builder.Services.AddSingleton(sp => new AuBtechReviewAgent.GalleryStore(galleryOptions, builder.Environment.ContentRootPath, sp.GetRequiredService<AuBtechReviewAgent.RunStore>()));

var synthesisOptions = builder.Configuration.GetSection("Synthesis").Get<AuBtechReviewAgent.SynthesisOptions>() ?? new AuBtechReviewAgent.SynthesisOptions();

var reviewModules = AuBtechReviewAgent.ReviewModulesOptions.From(builder.Configuration, builder.Environment.IsDevelopment());
var reviewEngine = new AuBtechReviewAgent.PrismaReviewEngine(modelApiKey, elsevierApiKey, ieeeApiKey, scholarApiKey, supportStatement, runsOptions)
{
    Modules = reviewModules,
    OpenSources = openSources,
    Llm = llmOptions,
    ServerModelKeys = serverModelKeys,
    Cache = reviewCache,
    Synthesis = synthesisOptions,
    MetricsStore = metricsStore,
    LivingVersions = new AuBtechReviewAgent.LivingVersionStore(Path.Join(builder.Environment.ContentRootPath, "App_Data", "living")),
};
builder.Services.AddSingleton(reviewEngine);
builder.Services.AddSingleton(reviewEngine.Store);
var multivocalPlanner = new AuBtechReviewAgent.MultivocalPlanner(reviewEngine.Store)
{
    SeedStudies = Math.Clamp(openSources.SeedStudies, 0, 50),
    SeedChainingPerDirection = Math.Clamp(openSources.SeedChainingPerDirection, 1, AuBtechReviewAgent.CitationSeeds.PoolPerDirection),
    ScreeningModel = llmOptions.ModelFor("screening"),
    SecondScreenerModel = llmOptions.HasSecondScreenerModel ? llmOptions.SecondScreenerModel.Trim() : "",
    AllowQuickRun = reviewModules.IsPreview("multivocal"),
    ScreeningTemperature = llmOptions.PlannedTemperature,
};
builder.Services.AddSingleton(multivocalPlanner);
var multivocalSearcher = new AuBtechReviewAgent.MultivocalSearcher(reviewEngine.Store, multivocalPlanner, key => AuBtechReviewAgent.GreySourceCatalog.Create(key, openSources.ContactEmail),
    reviewEngine.CreateServerSource);
builder.Services.AddSingleton(multivocalSearcher);
var multivocalLlm = llmOptions;
var multivocalChat = () => (Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService?)AuBtechReviewAgent.LlmRecording.Current
    ?? AuBtechReviewAgent.LlmFactory.CreateForReview(multivocalLlm, modelApiKey, runsOptions.MaxConcurrentRuns);
var multivocalScreener = new AuBtechReviewAgent.MultivocalScreener(reviewEngine.Store, multivocalPlanner, multivocalSearcher,
    multivocalChat, reviewEngine.Cache, multivocalLlm.ModelFor("screening"), multivocalLlm.ParallelismFor("screening"), multivocalLlm.ModelFor)
{
    CitationGraph = () => new AuBtechReviewAgent.OpenAlexSource(openSources.ContactEmail, openSources.OpenAlexApiKey),
    SeedStudies = multivocalPlanner.SeedStudies,
    SeedChainingPerDirection = multivocalPlanner.SeedChainingPerDirection,
};
builder.Services.AddSingleton(multivocalScreener);
builder.Services.AddSingleton(new AuBtechReviewAgent.WebReviewPlanner(reviewEngine.Store, multivocalChat) { ScreeningModel = llmOptions.ModelFor("screening") });
var multivocalPages = new AuBtechReviewAgent.MultivocalPages(reviewEngine.Store, multivocalSearcher, new AuBtechReviewAgent.PageFetcher(),
    (paper, folder) => AuBtechReviewAgent.FullTextDownloader.IngestAndChunkPaperAsync(paper, folder, openSources.ContactEmail));
builder.Services.AddSingleton(multivocalPages);
var multivocalQuality = new AuBtechReviewAgent.MultivocalQualityAssessor(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalScreener,
    multivocalPages, multivocalChat, reviewEngine.Cache, llmOptions.Model, llmOptions.QualityParallelism);
builder.Services.AddSingleton(multivocalQuality);
var multivocalMapper = new AuBtechReviewAgent.MultivocalMapper(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalQuality,
    multivocalChat, llmOptions.Model);
builder.Services.AddSingleton(multivocalMapper);
var multivocalExtractor = new AuBtechReviewAgent.MultivocalExtractor(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalQuality,
    multivocalMapper, multivocalPages, multivocalChat, reviewEngine.Cache, llmOptions.Model, llmOptions.QualityParallelism);
builder.Services.AddSingleton(multivocalExtractor);
var multivocalSynthesiser = new AuBtechReviewAgent.MultivocalSynthesiser(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalQuality,
    multivocalMapper, multivocalExtractor, multivocalPages, multivocalChat, llmOptions.Model, reviewEngine.Cache);
builder.Services.AddSingleton(multivocalSynthesiser);
var multivocalReporter = new AuBtechReviewAgent.MultivocalReporter(reviewEngine.Store, multivocalPlanner, multivocalSearcher, multivocalScreener, multivocalPages,
    multivocalQuality, multivocalMapper, multivocalExtractor, multivocalSynthesiser);
builder.Services.AddSingleton(multivocalReporter);
var multivocalWriter = new AuBtechReviewAgent.MultivocalWriter(reviewEngine.Store, multivocalReporter, multivocalPages, multivocalChat,
    llmOptions.Model, llmOptions.QualityParallelism, reviewEngine.Cache, metricsStore, llmOptions.ModelFor("citation-check"));
builder.Services.AddSingleton(multivocalWriter);
var multivocalRunner = new AuBtechReviewAgent.MultivocalRunner(reviewEngine.Store, multivocalSearcher, multivocalScreener, multivocalQuality,
    multivocalMapper, multivocalExtractor, multivocalSynthesiser, multivocalPages, multivocalWriter,
    () => AuBtechReviewAgent.LlmFactory.CreateForReview(multivocalLlm, modelApiKey, runsOptions.MaxConcurrentRuns), llmOptions.Model)
    {
        Coordinator = reviewEngine.Coordinator,
        ReferenceLookup = AuBtechReviewAgent.PrismaReviewEngine.DefaultReferenceLookup,
        ReferenceContact = openSources,
        KeepAllAnswers = builder.Environment.IsDevelopment(),
    };
builder.Services.AddSingleton(multivocalRunner);
reviewEngine.AddCanceller(multivocalRunner.Cancel);
builder.Services.AddSingleton(reviewModules);

builder.Services.AddHostedService<AuBtechReviewAgent.SessionCleanupWorker>();
AuBtechReviewAgent.SharedRuns.Add(builder.Services, builder.Configuration);
AuBtechReviewAgent.LoadBalancerHealth.Add(builder.Services, builder.Configuration);
bool apiEnabled = builder.Configuration.GetValue("Api:Enabled", builder.Environment.IsDevelopment());
AuBtechReviewAgent.ApiEndpoints.AddModelKeyCheck(builder.Services);
if (apiEnabled) AuBtechReviewAgent.ApiEndpoints.AddReviewApi(builder.Services);
AuBtechReviewAgent.EmbedSetup.AddEmbed(builder.Services, builder.Configuration, apiEnabled);
AuBtechReviewAgent.ApiSwitch.Register(builder.Services, apiEnabled);

AuBtechReviewAgent.ResponseCompressionSetup.AddTextCompression(builder.Services);

var app = builder.Build();

AuBtechReviewAgent.AppLog.Factory = app.Services.GetRequiredService<ILoggerFactory>();
var startupLog = AuBtechReviewAgent.AppLog.For("Startup");
startupLog.LogInformation("Language model: {Model}", llmOptions.DisplayName);
foreach (string warning in stageEffortWarnings) startupLog.LogWarning("{Warning}", warning);
if (string.IsNullOrWhiteSpace(openSources.ContactEmail))
    startupLog.LogWarning("OpenSources:ContactEmail is not set. OpenAlex, Crossref and Unpaywall ask for a contact e-mail; Unpaywall does not work without one.");

AuBtechReviewAgent.SharedRuns.Attach(app.Services, reviewEngine, app.Configuration);
int interrupted = reviewEngine.MarkInterruptedRuns();
if (interrupted > 0) startupLog.LogInformation("Marked {Count} unfinished run(s) as interrupted.", interrupted);

app.UseForwardedHeaders();

bool isDevelopment = app.Environment.IsDevelopment();
var embedOptions = app.Services.GetRequiredService<AuBtechReviewAgent.EmbedOptions>();
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        AuBtechReviewAgent.SecurityHeaders.Apply(context.Response.Headers, isDevelopment, context.Request.Path, embedOptions);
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
AuBtechReviewAgent.ErrorPages.Use(app);

app.UseHttpsRedirection();
AuBtechReviewAgent.EmbedSetup.UseEmbed(app);
AuBtechReviewAgent.ResponseCompressionSetup.UseTextCompression(app);
app.UseAntiforgery();
app.MapStaticAssets();

app.UseRateLimiter();
AuBtechReviewAgent.SiteRateLimits.UseRequestBodyLimit(app, siteLimits);

AuBtechReviewAgent.WorkspaceDownloads.MapWorkspaceDownloads(app, reviewEngine, multivocalWriter, multivocalReporter);
AuBtechReviewAgent.DepositDownload.MapDepositDownload(app, app.Services.GetRequiredService<AuBtechReviewAgent.PrismaReviewEngine>(), multivocalWriter);

AuBtechReviewAgent.MetricsDownloads.MapMetricsDownloads(app, metricsStore, app.Services.GetRequiredService<AuBtechReviewAgent.ReviewModulesOptions>(), metricsOptions.Prices);

var siteConfiguration = app.Configuration;
app.MapGet("/robots.txt", (HttpRequest request) =>
    Results.Text(AuBtechReviewAgent.SiteSeo.RobotsTxt(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request)), "text/plain; charset=utf-8"));
app.MapGet("/llms.txt", (HttpRequest request) =>
    Results.Text(AuBtechReviewAgent.LlmsTxt.Build(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request), apiEnabled), "text/plain; charset=utf-8"));
var siteBuilt = AuBtechReviewAgent.SiteSeo.BuildDate();
app.MapGet("/sitemap.xml", (HttpRequest request, AuBtechReviewAgent.GalleryStore gallery, AuBtechReviewAgent.ReviewModulesOptions modules) =>
    Results.Text(AuBtechReviewAgent.SiteSeo.SitemapXml(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request), siteBuilt,
        AuBtechReviewAgent.GalleryCard.SitemapPages(gallery, modules).Concat(AuBtechReviewAgent.WikiDocs.SitemapPages)), "application/xml; charset=utf-8"));
bool serverModelKey = !string.IsNullOrWhiteSpace(modelApiKey) && !modelApiKey.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase);
app.MapGet("/health", () =>
{
    var report = AuBtechReviewAgent.SiteHealth.Build(reviewEngine, serverModelKey, DateTime.UtcNow, multivocalRunner.ActiveRunCount);
    return Results.Json(report, statusCode: report.Status == "unhealthy" ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK);
});

AuBtechReviewAgent.LoadBalancerHealth.Map(app);

app.MapGet("/.well-known/security.txt", (HttpRequest request) =>
    Results.Text(AuBtechReviewAgent.SiteSeo.SecurityTxt(AuBtechReviewAgent.SiteSeo.BaseUrl(siteConfiguration, request), DateTime.UtcNow), "text/plain; charset=utf-8"));

if (apiEnabled) AuBtechReviewAgent.ApiEndpoints.MapReviewApi(app); else AuBtechReviewAgent.ApiEndpoints.HideReviewApi(app);
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
