using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using FsCheck.Fluent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The public API under FsCheck (#817), through the whole app in memory: no request gives a 5xx, every answer has the shape
/// the API writes and /openapi/v1.json declares, and nothing is answered or started without the key it needs. One app per
/// property; the model is never asked, because no request can start a review without a key that fits.
/// </summary>
[Collection(ApiCollection.Name)]
public class ApiFuzzTests
{
    private const int Cases = 200;
    private static readonly Regex Canonical = new(@"^/api/v1/reviews(/[0-9a-f-]{36}(/(report|evidence|citations))?|/plan)?$", RegexOptions.Compiled);

    private static void AssertProblem(ApiAnswer a)
    {
        Assert.Equal("application/problem+json", a.ContentType);
        using var doc = JsonDocument.Parse(a.Body);
        Assert.Equal(a.Status, doc.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("title").GetString()));
    }

    /// <summary>
    /// True when the call limit answered, as a problem. The limit counts every call of one key (the runs' own keys are in
    /// most requests) before the route, the key check and the origin check run, so after a few hundred cases any request
    /// may be answered 429 "Too many calls" instead of its own answer (#862). Nothing else is judged on such an answer.
    /// </summary>
    private static bool CallLimited(FsFuzz.ApiRequest request, ApiAnswer a)
    {
        if (a.Status != 429) return false;
        AssertProblem(a);
        using var doc = JsonDocument.Parse(a.Body);
        if (doc.RootElement.GetProperty("title").GetString() != "Too many calls") return false;
        // Every call comes from a new address, so only a key's counter can be full: a call with no key is never limited.
        Assert.True(request.Headers.Any(h => string.Equals(h.Name, ApiEndpoints.MistralKeyHeader, StringComparison.OrdinalIgnoreCase)), "answered 429 to a call with no key");
        return true;
    }

    private static void AssertSafe(ApiFuzzTarget target, ApiAnswer a)
    {
        // A 5xx is a bug, but an unexpected exception must still be a problem answer, never the HTML error page (#855).
        if (a.Status >= 500) Assert.True(a.ContentType == "application/problem+json", $"answered {a.Status} as {a.ContentType}: {a.Body}");
        Assert.True(a.Status < 500, $"answered {a.Status}: {a.Body}");
        Assert.DoesNotContain(ApiTestHost.ServerKey, a.Body);
        Assert.DoesNotContain(target.KeyA, a.Body);
        Assert.DoesNotContain(target.KeyB, a.Body);
    }

    [Fact]
    public void The_requests_reach_every_endpoint_and_every_kind_of_oddity()
    {
        var requests = FsFuzz.CoverageSample(FsFuzz.Requests.Generator);
        Assert.Contains(requests, r => r.Method == "GET" && r.Path.EndsWith("/{A}/report"));
        Assert.Contains(requests, r => r.Method == "GET" && r.Path.EndsWith("/{A}/evidence"));
        Assert.Contains(requests, r => r.Method == "GET" && r.Path.EndsWith("/{B}/citations"));
        Assert.Contains(requests, r => r.Path == "/mcp" && r.Body != null && r.Body.Contains("explain_sentence"));
        Assert.Contains(requests, r => r.Method == "POST" && r.Path == "/api/v1/reviews/plan" && r.Body != null);
        Assert.Contains(requests, r => r.Path == "/mcp" && r.Body != null && r.Body.Contains("plan_literature_review"));
        Assert.Contains(requests, r => r.Method == "DELETE" && r.Headers.Any(h => h.Name == "X-Edit-Key" && h.Value == "{keyB}"));
        Assert.Contains(requests, r => r.Method == "POST" && r.Body is { Length: > 60_000 });
        Assert.Contains(requests, r => r.Path.Contains("%2F") || r.Path.Contains("%2e%2e"));
        Assert.Contains(requests, r => r.Path.Length > 1000);
        Assert.Contains(requests, r => r.Headers.Count(h => h.Name == "X-Mistral-Key") > 1);
        Assert.Contains(requests, r => r.Headers.Any(h => h.Value.Length > 5000));
        Assert.Contains(requests, r => r.Path == "/mcp" && r.Body != null && r.Body.Contains("cancel_review"));
        Assert.Contains(requests, r => r.Body != null && r.ContentType != "application/json");
        Assert.Contains(requests, r => r.Body == "");
        Assert.All(FsFuzz.ShrinkRequest(requests.First(r => r.Body != null && r.Headers.Length > 1)), smaller => Assert.NotEqual(requests.First(), smaller));
    }

    [Fact]
    public void No_request_gets_a_5xx_or_an_answer_in_the_wrong_shape()
    {
        using var target = new ApiFuzzTarget();
        var operations = target.Operations();
        FsFuzz.Check("api requests", FsFuzz.Requests, request =>
        {
            var a = target.Send(request);
            if (a == null) return;
            AssertSafe(target, a);
            if (CallLimited(request, a)) return;
            string path = target.Expand(request.Path);
            // Judged by the path the server was asked for, not the one written: "..%2e" segments fold away on the client, and a
            // request that lands on "/" is the site's own page, answered as HTML, not an API problem (#862).
            if (a.SentPath.StartsWith("/api/v1", StringComparison.Ordinal) && a.Status >= 400 && a.Body.Length > 0) AssertProblem(a);
            if (!Canonical.IsMatch(path)) return;
            string template = Regex.Replace(path, "/[0-9a-f-]{36}", "/{id}");
            if (!operations.TryGetValue(request.Method + " " + template, out var declared)) return;
            Assert.True(declared.TryGetValue(a.Status, out var types), $"answered {a.Status}, the description lists {string.Join(", ", declared.Keys)}");
            if (types!.Length > 0) Assert.Contains(a.ContentType, types);
            Assert.Contains("no-store", a.Headers);
            if (path.Count(c => c == '/') >= 4 && Guid.TryParse(path.Split('/')[4], out var routeId) && routeId == target.NoRun) Assert.Equal(404, a.Status);
        }, Cases, r => r.ToString());
    }

    [Fact]
    public void A_start_without_a_usable_key_starts_nothing()
    {
        using var target = new ApiFuzzTarget();
        int runs = Directory.GetDirectories(target.Host.Root).Length;
        static FsFuzz.ApiRequest Keyless(FsFuzz.ApiRequest r) =>
            r with { Headers = r.Headers.Select(h => h.Name == ApiEndpoints.MistralKeyHeader ? (h.Name, new string(h.Value.Where(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or ':')).ToArray())) : h).ToArray() };
        FsFuzz.Check("api start", FsFuzz.StartRequests, request =>
        {
            var a = target.Send(Keyless(request));
            if (a == null) return;
            AssertSafe(target, a);
            if (CallLimited(request, a)) return;
            Assert.True(a.Status is 400 or 401 or 415, $"answered {a.Status}: {a.Body}");
            AssertProblem(a);
        }, Cases, r => Keyless(r).ToString());
        Assert.Equal(runs, Directory.GetDirectories(target.Host.Root).Length);
        Assert.Equal(2, target.Host.KeysSeenByModel.Count);
    }

    [Fact]
    public void A_plan_never_starts_writes_or_asks_the_model_whatever_the_body()
    {
        using var target = new ApiFuzzTarget();
        int runs = Directory.GetDirectories(target.Host.Root).Length;
        int asked = target.Host.KeysSeenByModel.Count;
        FsFuzz.Check("api plan", FsFuzz.PlanRequests, request =>
        {
            var a = target.Send(request);
            if (a == null) return;
            AssertSafe(target, a);
            Assert.True(a.Status is 200 or 400 or 401 or 415 or 429, $"answered {a.Status}: {a.Body}");
            Assert.Contains("no-store", a.Headers);
            if (a.Status == 200)
            {
                Assert.Equal("application/json", a.ContentType);
                Assert.True(JsonDocument.Parse(a.Body).RootElement.TryGetProperty("canStart", out _));
            }
            else AssertProblem(a);
        }, Cases, r => r.ToString());
        Assert.Equal(runs, Directory.GetDirectories(target.Host.Root).Length);
        Assert.Equal(asked, target.Host.KeysSeenByModel.Count);
        Assert.Equal(0, target.Host.Engine.Coordinator.Queued);
    }

    [Fact]
    public void A_cancel_with_any_key_but_the_runs_own_is_refused()
    {
        using var target = new ApiFuzzTarget();
        string OwnKey(FsFuzz.ApiRequest r) => target.Expand(r.Path).EndsWith(target.RunA.ToString()) ? target.KeyA : target.KeyB;
        FsFuzz.ApiRequest NotOwn(FsFuzz.ApiRequest r) => r with { Headers = r.Headers.Where(h => h.Name != ApiEndpoints.EditKeyHeader || target.Expand(h.Value) != OwnKey(r)).ToArray() };
        FsFuzz.Check("api cancel", FsFuzz.CancelRequests, request =>
        {
            var a = target.Send(NotOwn(request));
            if (a == null) return;
            AssertSafe(target, a);
            AssertProblem(a);
            if (CallLimited(request, a)) return;
            bool exists = !target.Expand(request.Path).EndsWith(target.NoRun.ToString());
            string given = string.Join(",", NotOwn(request).Headers.Where(h => h.Name == ApiEndpoints.EditKeyHeader).Select(h => target.Expand(h.Value).Trim()).Where(v => v.Length > 0));
            int expected = !exists ? 404 : string.IsNullOrWhiteSpace(given) ? 401 : 403;
            Assert.True(a.Status == expected, $"answered {a.Status}, expected {expected}: {a.Body}");
        }, Cases, r => NotOwn(r).ToString());
        foreach (var id in new[] { target.RunA, target.RunB })
            Assert.False(target.Host.Engine.IsRunActive(id));
    }

    [Fact]
    public void No_call_of_the_MCP_address_gets_a_5xx()
    {
        using var target = new ApiFuzzTarget();
        FsFuzz.Check("mcp requests", FsFuzz.McpRequests, request =>
        {
            var a = target.Send(request);
            if (a == null) return;
            AssertSafe(target, a);
            Assert.True(a.Status < 500);
        }, Cases, r => r.ToString());
    }

    [Fact]
    public void An_MCP_call_with_an_origin_that_is_not_the_sites_own_is_refused_and_one_without_is_not()
    {
        using var target = new ApiFuzzTarget();
        var requests = FsFuzz.CoverageSample(FsFuzz.McpRequests.Generator);
        Assert.Contains(requests, r => r.Headers.Any(h => h.Name == "Origin" && h.Value == "http://localhost"));
        Assert.Contains(requests, r => r.Headers.Any(h => h.Name == "Origin" && h.Value == "http://evil.example"));
        FsFuzz.Check("mcp origin", FsFuzz.McpRequests, request =>
        {
            // The test host's own address is http://localhost. A blank value may or may not reach the server, so it is not judged.
            var origins = request.Headers.Where(h => h.Name == "Origin").Select(h => h.Value.Trim()).ToList();
            if (origins.Any(o => o.Length == 0)) return;
            var a = target.Send(request);
            if (a == null) return;
            AssertSafe(target, a);
            if (CallLimited(request, a)) return;
            bool own = origins.Count == 1 && origins[0].TrimEnd('/').Equals("http://localhost", StringComparison.OrdinalIgnoreCase);
            if (origins.Count == 0 || own) Assert.True(a.Status != 403, $"answered 403: {a.Body}");
            else
            {
                Assert.Equal(403, a.Status);
                AssertProblem(a);
            }
        }, Cases, r => r.ToString());
    }
}
