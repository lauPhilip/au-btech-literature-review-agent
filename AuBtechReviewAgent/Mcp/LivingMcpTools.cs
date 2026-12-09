using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AuBtechReviewAgent;

// The living review's MCP tools (decision 0029, step L6), on the same terms as the API (ReviewApi.Living). They are
// listed only while the living card opens on this server (McpSetup's tools filter reads ReviewModulesOptions.Shows), so
// they stay out of sight in production until the card is switched on; a call while the card is closed is refused by the
// API's own checks. start_living_review starts version 1 with its plan, and update_living_review makes the next version
// of a finished living run with that run's edit key; the update repeats the earlier version's own request with the
// caller's key, so it takes no other field. Both answer as start_literature_review does.
[McpServerToolType]
public sealed class LivingMcpTools(ReviewApi reviews, IHttpContextAccessor http, IConfiguration configuration)
{
    public static readonly string[] Names = { "start_living_review", "update_living_review" };

    private HttpContext Context => http.HttpContext ?? throw new McpException("The MCP server answers over HTTP only.");

    [McpServerTool(Name = "start_living_review", UseStructuredContent = true, ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true), Description(
        "Starts a living systematic review (PRISMA 2020 and PRISMA-LSR), version 1, with the caller's own Mistral key in the X-Mistral-Key header. " +
        "The plan says how often it is searched again, an optional end date, and after how many updates in a row with no new study it retires. " +
        "The server keeps no key between versions: call update_living_review with the run id and edit key when an update is due. " +
        "Returns at once with the run id and its edit key; poll get_review_status until the stage is Complete.")]
    public async Task<ReviewStarted> StartLivingReview(
        [Description("The search words, the primary query.")] string searchWords,
        [Description("What a study must be about to be included.")] string inclusion,
        [Description("What the review should find out.")] string? objective = null,
        [Description("What leaves a study out.")] string? exclusion = null,
        [Description("Up to four extra search strings; left out, the model proposes them.")] string[]? searchStrings = null,
        [Description("First publication year, 0 for no limit.")] int yearFrom = 0,
        [Description("Last publication year, 0 for no limit.")] int yearTo = 0,
        [Description("Databases: arxiv, scopus, ieee, openalex, semanticscholar, crossref. Left out: every one the keys reach.")] string[]? databases = null,
        [Description("Up to four research questions.")] string[]? researchQuestions = null,
        [Description("How often it is searched again: monthly, quarterly, six-monthly or yearly.")] string cadence = LivingProfile.DefaultCadence,
        [Description("The day it stops being living, as year-month-day, such as 2028-12-31; after the first planned update and at most 10 years ahead. Left out: no end date.")] string? endDate = null,
        [Description("After how many updates in a row with no new study it retires, from 1 to 12.")] int retireAfterQuietUpdates = LivingProfile.DefaultQuietUpdates,
        [Description("True to start even when a field reads like an instruction to the model; the phrases are recorded in the protocol.")] bool acceptFlaggedInput = false)
    {
        var context = Context;
        var body = new StartReviewBody
        {
            SearchWords = searchWords, Inclusion = inclusion, Objective = objective, Exclusion = exclusion,
            SearchStrings = searchStrings?.ToList(), YearFrom = yearFrom, YearTo = yearTo, Databases = databases?.ToList(),
            ResearchQuestions = researchQuestions?.ToList(), AcceptFlaggedInput = acceptFlaggedInput,
            Living = new LivingPlan(cadence, endDate, retireAfterQuietUpdates),
        };
        return ReviewMcpTools.Answer(await reviews.StartAsync(body, ApiEndpoints.KeysFrom(context.Request),
            RunQuotaService.NormalizeClientAddress(context.Connection.RemoteIpAddress), SiteSeo.BaseUrl(configuration, context.Request)));
    }

    [McpServerTool(Name = "update_living_review", UseStructuredContent = true, ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true), Description(
        "Makes the next version of a finished living review, with the caller's own Mistral key in the X-Mistral-Key header and the edit key that " +
        "start_living_review (or an earlier update) returned. It repeats the search with the same question, criteria, databases and search strings, " +
        "screens only records no earlier version screened, and makes version 2, 3 and so on when it includes a new study, or a short note (1.1, 1.2) when not. " +
        "A review that has retired, as its plan says, is not updated. Returns at once with the new run's id and edit key.")]
    public async Task<ReviewStarted> UpdateLivingReview(
        [Description("The run id of the living review's latest version.")] string id,
        [Description("The edit key of that run.")] string editKey)
    {
        var context = Context;
        var body = new StartReviewBody { UpdatesRun = ReviewMcpTools.RunId(id) };
        return ReviewMcpTools.Answer(await reviews.StartAsync(body, ApiEndpoints.KeysFrom(context.Request),
            RunQuotaService.NormalizeClientAddress(context.Connection.RemoteIpAddress), SiteSeo.BaseUrl(configuration, context.Request), editKey));
    }
}
