using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// Which language model the review uses, bound from the "Llm" section of appsettings.json. Provider "Mistral" (default)
// uses the Mistral API, at the global endpoint by default; set MistralBaseUrl to LlmFactory.MistralEuUrl to have prompts,
// papers and answers processed in the EU, at 1.1 times the price. Provider "OpenAICompatible" talks to any server that
// implements the OpenAI chat completions API through BaseUrl (ending before /chat/completions): a local Ollama
// (http://localhost:11434/v1), LM Studio, vLLM, llama.cpp server, or a hosted service. With a local model the whole review
// can run without sending anything to a commercial provider. ApiKey is for that server only; keep it in user-secrets.
// Providers "OpenAI", "Gemini" and "Anthropic" (Claude) use the profiles in ModelProvider.cs (#1120): their address, the server key's name and
// their default models. A Model or FastModel left at Mistral's default names is replaced by the provider's own
// (WithProviderDefaults), so switching the provider alone is enough; CheckProvider refuses a provider name not in the list.
// Claude takes no temperature, so the protocol plans its decisions at the model's default (PlannedTemperature, #1371).
// ForProvider gives the settings for a run on another provider's key (#1366): that provider's default models, a fast
// model only when the server uses one, and no second screener, since the server's names belong to its own provider.
// OfferOtherProviders (on by default) lets a visitor bring a key for any hosted provider besides Mistral and the
// server's own (Offers). Lau chose to offer OpenAI, Gemini and Claude without a benchmark by TraceableAI, labelled as
// not tested (decision 0024, ModelProvider.Tested); a deployment switches it off to offer only Mistral.
// AllowLocalModels (off by default) lets a visitor name their own OpenAI-compatible server, such as Ollama, with
// ForLocal (#1403). Only a self-hosted or Docker install turns it on: the server makes the calls, so on a public site
// the address would be the server's own network, and any address a visitor types would be a request forgery risk.
//
// QualityParallelism is how many items one run sends to the main model at once (extraction, coding, writing, and every
// stage when there is no fast model); reasoning models take 30 to 110 seconds a call, so the calls are bound by waiting,
// not by the server's throughput. ScreeningParallelism is its earlier name, still read when it is not set.
//
// ReasoningEffort (hosted providers only) is sent with every call. Reasoning models such as Mistral Large 4 use "high" when it is
// left out, which made a review several times slower; empty means it is not sent, and a model that does not accept it is
// asked again without it. FastModel is an optional second model for the narrow, high-volume checks of a systematic review
// (FastStages: the peer-review filter, both screenings and the citation checks); everything that writes or reasons stays
// on Model. FastReasoningEffort "none" switches reasoning off on Mistral Small 4.
//
// StageReasoningEffort maps a stage name (LlmStage) to the effort sent for that stage's calls to the main model, so a
// stage that edits rather than reasons can think less (#1036); stages not in the map use ReasoningEffort. It is empty by
// default. CheckStageReasoningEffort runs at startup: an effort outside none, low, medium and high stops the app, and a
// stage name that no code uses, or a stage that goes to another model, gives a warning. KnownStages lists the stage names
// the code sets; a test keeps it in step with every stage label the app passes to LlmStage.Begin.
//
// SecondScreenerModel is an optional model for the second, independent screening (#777): two prompts on one model share
// its blind spots, so their kappa can look better than the real agreement. Empty, or the first screening's model: both
// screenings use one model. The multivocal review uses it too (#792) and writes its protocol, method and statement on AI
// use from the models used. The display names are for the methods text, e.g. "mistral-large-latest (Mistral API)".
//
// RetryAsEdit sends a rejected answer back as an edit of that answer rather than the whole prompt again (#1037). It is off
// until the benchmark (#1018) shows it keeps the verdicts; Program.cs copies it into LlmJson.RetryAsEditDefault.
public class LlmOptions
{
    public string Provider { get; set; } = "Mistral";
    public string Model { get; set; } = "mistral-large-latest";

    public string BaseUrl { get; set; } = "";

    public string ApiKey { get; set; } = "";

    public string MistralBaseUrl { get; set; } = LlmFactory.MistralBaseUrl;

    public int ScreeningParallelism { get; set; } = 8;

    private int? _qualityParallelism;

    public int QualityParallelism
    {
        get => _qualityParallelism ?? ScreeningParallelism;
        set => _qualityParallelism = value;
    }

    public int FastParallelism { get; set; } = 16;

    public int ParallelismFor(string stage) => Math.Max(1, HasFastModel && FastStages.Contains(stage) ? FastParallelism : QualityParallelism);

    public string ReasoningEffort { get; set; } = "low";

    public Dictionary<string, string> StageReasoningEffort { get; set; } = new(StringComparer.Ordinal);

    public string ReasoningEffortFor(string stage) =>
        StageReasoningEffort.TryGetValue(stage, out var effort) && !string.IsNullOrWhiteSpace(effort) ? effort.Trim().ToLowerInvariant() : ReasoningEffort;

    public static readonly IReadOnlyList<string> ReasoningEfforts = new[] { "none", "low", "medium", "high" };

    public static readonly IReadOnlySet<string> KnownStages = new SortedSet<string>(StringComparer.Ordinal)
    {
        "artifact", "automated-peer-review", "citation-check", "citation-recheck", "citation-repair", "citation-repair-sense",
        "cited-sections", "closing", "coverage-fill", "discussion", "extraction", "extraction-support", "front-matter", "outline",
        "peer-review-filter", "practitioner-summary", "prior-reviews", "report-draft", "screening", "screening-second", "screening-third", "search-perspectives",
        "style", "thematic-codebook", "thematic-coding", "thematic-coding-second", "theme-repeats", "theme-sections",
        "search", "quality", "map", "synthesis", "writing", "checking",
    };

    public IReadOnlyList<string> CheckStageReasoningEffort()
    {
        var bad = StageReasoningEffort.Where(e => !ReasoningEfforts.Contains((e.Value ?? "").Trim().ToLowerInvariant())).ToList();
        if (bad.Count > 0)
            throw new InvalidOperationException("Llm:StageReasoningEffort has an effort that is not " + string.Join(", ", ReasoningEfforts) + ": " +
                string.Join(", ", bad.Select(e => $"{e.Key} = '{e.Value}'")) + ".");
        var warnings = new List<string>();
        var unknown = StageReasoningEffort.Keys.Where(k => !KnownStages.Contains(k)).ToList();
        if (unknown.Count > 0)
            warnings.Add($"Llm:StageReasoningEffort names stages that no call uses: {string.Join(", ", unknown)}. The known stages are {string.Join(", ", KnownStages)}.");
        var elsewhere = StageReasoningEffort.Keys.Where(k => KnownStages.Contains(k) && ModelFor(k) != Model).ToList();
        if (elsewhere.Count > 0)
            warnings.Add($"Llm:StageReasoningEffort names stages that go to another model, so their entry is not used: {string.Join(", ", elsewhere)}.");
        if (StageReasoningEffort.Count > 0 && IsOpenAICompatible)
            warnings.Add("Llm:StageReasoningEffort is only sent to the hosted providers (Mistral, OpenAI, Gemini, Anthropic); it is not used with Provider OpenAICompatible.");
        return warnings;
    }

    public string FastModel { get; set; } = "";

    public string FastReasoningEffort { get; set; } = "none";

    public static readonly IReadOnlySet<string> FastStages = new HashSet<string>(StringComparer.Ordinal)
    {
        "peer-review-filter", "prior-reviews", "screening", "screening-second", "citation-check", "citation-recheck",
    };

    public bool HasFastModel => !string.IsNullOrWhiteSpace(FastModel) && !FastModel.Trim().Equals(Model.Trim(), StringComparison.Ordinal);

    public string SecondScreenerModel { get; set; } = "";

    public bool RetryAsEdit { get; set; }

    public string? SecondScreenerReasoningEffort { get; set; }

    public const string SecondScreeningStage = "screening-second";

    public bool HasSecondScreenerModel => !string.IsNullOrWhiteSpace(SecondScreenerModel) &&
        !SecondScreenerModel.Trim().Equals(RoutedModelFor("screening").Trim(), StringComparison.Ordinal);

    public string ModelFor(string stage) => stage == SecondScreeningStage && HasSecondScreenerModel ? SecondScreenerModel.Trim() : RoutedModelFor(stage);

    private string RoutedModelFor(string stage) => HasFastModel && FastStages.Contains(stage) ? FastModel.Trim() : Model;

    public string DisplayNameFor(string stage) => NameOf(ModelFor(stage));

    public bool IsOpenAICompatible => Provider.Equals("OpenAICompatible", StringComparison.OrdinalIgnoreCase);

    public ModelProvider ProviderProfile => ModelProvider.Find(Provider) ?? ModelProvider.Mistral;

    public bool IsMistral => ProviderProfile == ModelProvider.Mistral;

    public bool TakesTemperature => ProviderProfile != ModelProvider.Anthropic;

    public string PlannedTemperature => TakesTemperature ? MethodsSectionWriter.ZeroTemperature : MethodsSectionWriter.DefaultTemperature;

    public bool OfferOtherProviders { get; set; } = true;

    public bool AllowLocalModels { get; set; }

    public LlmOptions ForLocal(string baseUrl, string model, string apiKey)
    {
        var copy = (LlmOptions)MemberwiseClone();
        copy.Provider = ModelProvider.OpenAICompatible.Name;
        copy.BaseUrl = baseUrl;
        copy.Model = model;
        copy.ApiKey = apiKey;
        copy.FastModel = "";
        copy.SecondScreenerModel = "";
        copy.SecondScreenerReasoningEffort = null;
        return copy;
    }

    public bool Offers(ModelProvider provider) =>
        provider.IsHosted && (provider == ModelProvider.Mistral || provider == ProviderProfile || OfferOtherProviders);

    public LlmOptions ForProvider(ModelProvider provider)
    {
        if (provider == ProviderProfile) return this;
        var copy = (LlmOptions)MemberwiseClone();
        copy.Provider = provider.Name;
        copy.Model = provider.DefaultModel;
        copy.FastModel = HasFastModel ? provider.DefaultFastModel : "";
        copy.SecondScreenerModel = "";
        copy.SecondScreenerReasoningEffort = null;
        return copy;
    }

    public void CheckProvider()
    {
        if (ModelProvider.Find(Provider) == null)
            throw new InvalidOperationException($"Llm:Provider '{Provider}' is not known. Use one of: {string.Join(", ", ModelProvider.All.Select(p => p.Name))}.");
    }

    public LlmOptions WithProviderDefaults()
    {
        var profile = ProviderProfile;
        if (IsMistral || !profile.IsHosted) return this;
        var copy = (LlmOptions)MemberwiseClone();
        if (string.IsNullOrWhiteSpace(Model) || Model.Trim() == ModelProvider.Mistral.DefaultModel) copy.Model = profile.DefaultModel;
        if (FastModel.Trim() == ModelProvider.Mistral.DefaultFastModel) copy.FastModel = profile.DefaultFastModel;
        return copy;
    }

    public string DisplayName => NameOf(Model);

    public LlmOptions ForFastModel() => new()
    {
        Provider = Provider, Model = FastModel.Trim(), BaseUrl = BaseUrl, ApiKey = ApiKey, MistralBaseUrl = MistralBaseUrl,
        ScreeningParallelism = FastParallelism, FastParallelism = FastParallelism, ReasoningEffort = FastReasoningEffort,
    };

    public LlmOptions ForSecondScreener() => new()
    {
        Provider = Provider, Model = SecondScreenerModel.Trim(), BaseUrl = BaseUrl, ApiKey = ApiKey, MistralBaseUrl = MistralBaseUrl,
        ScreeningParallelism = ParallelismFor(SecondScreeningStage), FastParallelism = ParallelismFor(SecondScreeningStage),
        ReasoningEffort = SecondScreenerReasoningEffort ?? FastReasoningEffort,
    };

    public LlmOptions WithoutSecondScreener()
    {
        var copy = (LlmOptions)MemberwiseClone();
        copy.SecondScreenerModel = "";
        return copy;
    }

    private string NameOf(string model) => IsOpenAICompatible
        ? $"{model} (OpenAI-compatible endpoint{(string.IsNullOrWhiteSpace(BaseUrl) ? "" : " " + SafeHost(BaseUrl))})"
        : $"{model} ({ProviderProfile.Label})";

    private static string SafeHost(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "";
}
