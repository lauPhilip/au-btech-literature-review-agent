using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// Which language model the review uses, bound from the "Llm" section of appsettings.json. Provider "Mistral" (default)
// uses the Mistral API, at the global endpoint by default; set MistralBaseUrl to LlmFactory.MistralEuUrl to have prompts,
// papers and answers processed in the EU, at 1.1 times the price. Provider "OpenAICompatible" talks to any server that
// implements the OpenAI chat completions API through BaseUrl (ending before /chat/completions): a local Ollama
// (http://localhost:11434/v1), LM Studio, vLLM, llama.cpp server, or a hosted service. With a local model the whole review
// can run without sending anything to a commercial provider. ApiKey is for that server only; keep it in user-secrets.
//
// QualityParallelism is how many items one run sends to the main model at once (extraction, coding, writing, and every
// stage when there is no fast model); reasoning models take 30 to 110 seconds a call, so the calls are bound by waiting,
// not by the server's throughput. ScreeningParallelism is its earlier name, still read when it is not set.
//
// ReasoningEffort (Mistral only) is sent with every call. Reasoning models such as Mistral Large 4 use "high" when it is
// left out, which made a review several times slower; empty means it is not sent, and a model that does not accept it is
// asked again without it. FastModel is an optional second model for the narrow, high-volume checks of a systematic review
// (FastStages: the peer-review filter, both screenings and the citation checks); everything that writes or reasons stays
// on Model. FastReasoningEffort "none" switches reasoning off on Mistral Small 4.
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

    public string FastModel { get; set; } = "";

    public string FastReasoningEffort { get; set; } = "none";

    public static readonly IReadOnlySet<string> FastStages = new HashSet<string>(StringComparer.Ordinal)
    {
        "peer-review-filter", "screening", "screening-second", "citation-check", "citation-recheck",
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
        : $"{model} (Mistral API)";

    private static string SafeHost(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "";
}
