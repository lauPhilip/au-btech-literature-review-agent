using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Web;

namespace AuBtechReviewAgent;

public class IeeeXploreSource : IAcademicSource
{
    private readonly string? _apiKey;
    private static readonly HttpClient _httpClient = new();
    private readonly List<string> _raw = new();

    public string SourceName => "IEEE Xplore API";

    /// <summary>The answer of the last search, as received (issue #469), so the run can save it with its SHA-256.</summary>
    public IReadOnlyList<string> LastRawResponses => _raw;

    public IeeeXploreSource(string? apiKey)
    {
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
    }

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
            string encodedQuery = HttpUtility.UrlEncode(query);
            string requestUrl = $"https://ieeexploreapi.ieee.org/api/v1/search/articles?apikey={_apiKey}&querytext={encodedQuery}&max_records={maxResults}&format=json";

            var response = await _httpClient.GetAsync(requestUrl);
            if (!response.IsSuccessStatusCode)
            {
                AppLog.For<IeeeXploreSource>().LogWarning("IEEE Xplore answered {Status}", response.StatusCode);
                return papers;
            }

            string rawJson = await response.Content.ReadAsStringAsync();
            // The key is part of the request's address; the answer should not repeat it, but no key may reach a run's files.
            _raw.Add(rawJson.Replace(_apiKey, "[key removed]", StringComparison.Ordinal));
            papers = Parse(rawJson);
        }
        catch (Exception ex)
        {
            AppLog.For<IeeeXploreSource>().LogWarning("IEEE Xplore failed: {Message}", ex.Message);
        }

        return papers;
    }

    /// <summary>The papers of one IEEE Xplore search answer.</summary>
    public static List<AcademicPaper> Parse(string rawJson)
    {
        var papers = new List<AcademicPaper>();
        using var jsonDocument = JsonDocument.Parse(rawJson);

        if (SourceJson.Has(jsonDocument.RootElement, "articles", JsonValueKind.Array, out var articlesElement))
        {
            foreach (var article in articlesElement.EnumerateArray())
            {
                if (article.ValueKind != JsonValueKind.Object) continue;
                // A field of the wrong type counts as missing (issue #816), so it gets the same stand-in as a missing one.
                string articleId = article.TryGetProperty("article_number", out var idProp) ? $"IEEE_{Scalar(idProp)}" : $"IEEE_{Guid.NewGuid()}";
                string title = Field(article, "title") ?? "Untitled Document";
                string abstractText = Field(article, "abstract") ?? string.Empty;
                string venue = Field(article, "publication_title") ?? "IEEE Publication";
                // publication_year is the reliable field; publication_date is free text ("12-15 Nov. 2025").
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

                // No invented fallback author: an empty list renders as an author-less APA reference.
                // Argument order is (Id, Title, Abstract, PublishedDate, Authors, JournalSource) - the date
                // and venue used to be swapped here, like the Scholar/ResearchGate bug fixed earlier.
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

    /// <summary>The string property, even when empty; null when it is missing, null or of another type.</summary>
    private static string? Field(JsonElement article, string name) =>
        article.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? SourceJson.Text(v) : null;

    /// <summary>A string or a number as text, otherwise "".</summary>
    private static string Scalar(JsonElement value) => value.ValueKind == JsonValueKind.Number ? value.GetRawText() : SourceJson.Text(value);
}
