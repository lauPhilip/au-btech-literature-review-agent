using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Web;

namespace AuBtechReviewAgent;

// IEEE Xplore as a source, with the user's own key; without a key the source is skipped.
// The key is part of the request address, so any copy of it is removed from the saved raw answer (issue #469), as no key
// may reach a run's files. A field of the wrong type counts as missing (issue #816) and gets the same stand-in.
// publication_year is the reliable year; publication_date is free text ("12-15 Nov. 2025") and only a fallback.
// No author is invented: an empty list renders as an author-less APA reference. The run's years go in start_year and
// end_year (issue #1114). A string written as concept blocks (BooleanQuery, issue #1027) goes in querytext with its
// brackets, quotes and AND/OR, which IEEE Xplore reads as Boolean.
public class IeeeXploreSource : IAcademicSource
{
    private readonly string? _apiKey;
    private static readonly HttpClient _httpClient = new();
    private readonly List<string> _raw = new();

    public string SourceName => "IEEE Xplore API";

    public IReadOnlyList<string> LastRawResponses => _raw;

    public SearchYears Years { get; }

    public IeeeXploreSource(string? apiKey, SearchYears years = default)
    {
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
        Years = years;
    }

    public string SearchScope => Years.Scope;

    public string QueryUrl(string query, int maxResults) =>
        $"https://ieeexploreapi.ieee.org/api/v1/search/articles?apikey={_apiKey}&querytext={HttpUtility.UrlEncode(BooleanQuery.TryParse(query)?.ForIeee() ?? BooleanQuery.Words(query))}&max_records={maxResults}&format=json"
        + (Years.Active ? $"&start_year={Years.From}&end_year={Years.To}" : "");

    public async Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5)
    {
        _raw.Clear();
        var papers = new List<AcademicPaper>();

        if (_apiKey == null)
        {
            AppLog.For<IeeeXploreSource>().LogWarning("IEEE Xplore skipped: no API key.");
            return papers;
        }

        try
        {
            string requestUrl = QueryUrl(query, maxResults);

            var response = await _httpClient.GetAsync(requestUrl);
            if (!response.IsSuccessStatusCode)
            {
                AppLog.For<IeeeXploreSource>().LogWarning("IEEE Xplore answered {Status}", response.StatusCode);
                return papers;
            }

            string rawJson = await response.Content.ReadAsStringAsync();
            _raw.Add(rawJson.Replace(_apiKey, "[key removed]", StringComparison.Ordinal));
            papers = Parse(rawJson);
        }
        catch (Exception ex)
        {
            AppLog.For<IeeeXploreSource>().LogWarning("IEEE Xplore failed: {Message}", ex.Message);
        }

        return papers;
    }

    public static List<AcademicPaper> Parse(string rawJson)
    {
        var papers = new List<AcademicPaper>();
        using var jsonDocument = JsonDocument.Parse(rawJson);

        if (SourceJson.Has(jsonDocument.RootElement, "articles", JsonValueKind.Array, out var articlesElement))
        {
            foreach (var article in articlesElement.EnumerateArray())
            {
                if (article.ValueKind != JsonValueKind.Object) continue;
                string articleId = article.TryGetProperty("article_number", out var idProp) ? $"IEEE_{Scalar(idProp)}" : $"IEEE_{Guid.NewGuid()}";
                string title = Field(article, "title") ?? "Untitled Document";
                string abstractText = Field(article, "abstract") ?? string.Empty;
                string venue = Field(article, "publication_title") ?? "IEEE Publication";
                string dateText = article.TryGetProperty("publication_year", out var yearProp) ? Scalar(yearProp) : Field(article, "publication_date") ?? "";
                string? doi = Field(article, "doi");
                string? htmlUrl = SourceJson.Web(Field(article, "html_url"));
                
                var authorsList = new List<string>();
                if (SourceJson.Has(article, "authors", JsonValueKind.Object, out var authorsRoot) && SourceJson.Has(authorsRoot, "authors", JsonValueKind.Array, out var authorsArray))
                {
                    foreach (var authorObj in authorsArray.EnumerateArray())
                    {
                        if (authorObj.ValueKind == JsonValueKind.Object && authorObj.TryGetProperty("full_name", out var nameProp))
                        {
                            authorsList.Add(nameProp.ValueKind == JsonValueKind.String ? SourceJson.Text(nameProp) : "Unknown Author");
                        }
                    }
                }

                papers.Add(new AcademicPaper(
                    articleId,
                    title,
                    abstractText,
                    $"Published: {dateText}",
                    authorsList,
                    venue,
                    doi,
                    htmlUrl
                ));
            }
        }
        return papers;
    }

    private static string? Field(JsonElement article, string name) =>
        article.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? SourceJson.Text(v) : null;

    private static string Scalar(JsonElement value) => value.ValueKind == JsonValueKind.Number ? value.GetRawText() : SourceJson.Text(value);
}
