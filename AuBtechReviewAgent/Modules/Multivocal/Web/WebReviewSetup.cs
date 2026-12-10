using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Registers the lean grey literature review's services (docs/roadmap/grey-review.md): the planner, the search and
// screening step, the page reader, the findings and themes steps, the report writer and the runner. The Tavily key is read from Tavily:ApiKey (the environment variable
// Tavily__ApiKey on the server, user-secrets locally) and never from appsettings.json; with none, the planner still
// works and a run stops before its search with a plain reason. The model is the multivocal review's, with the
// screening model named for the protocol. Its own page fetcher paces each site for web runs. Opens is the one place
// that says where the web review opens: only where the multivocal module is in preview, until W-6 switches the grey card
// to it; the privacy page and the model card ask here.
public static class WebReviewSetup
{
    public static bool Opens(ReviewModulesOptions modules) => modules.IsPreview("multivocal");

    public static void Add(IServiceCollection services, IConfiguration configuration, RunStore runs, Func<IChatCompletionService> chat, LlmOptions llm)
    {
        string key = configuration["Tavily:ApiKey"]?.Trim() ?? "";
        var planner = new WebReviewPlanner(runs, chat) { ScreeningModel = llm.ModelFor("screening") };
        var searcher = new WebSearcher(runs, planner, filter => key.Length == 0 ? null : new TavilySource(key, filter), chat, llm.ModelFor("screening"));
        var reader = new WebPageReader(runs, searcher, new PageFetcher());
        services.AddSingleton(planner);
        services.AddSingleton(searcher);
        services.AddSingleton(reader);
        var finder = new WebFinder(runs, planner, reader, chat, llm.ModelFor("extraction"));
        var themer = new WebThemer(runs, planner, finder, chat, llm.ModelFor("synthesis"));
        services.AddSingleton(finder);
        services.AddSingleton(themer);
        var writer = new WebReportWriter(runs, planner, reader, finder, themer, chat, llm.ModelFor("synthesis"));
        services.AddSingleton(writer);
        services.AddSingleton(new WebReviewRunner(runs, searcher, reader, finder, themer, writer));
    }
}
