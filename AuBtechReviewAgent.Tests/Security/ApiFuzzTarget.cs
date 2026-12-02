using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// What the API answered: the status, the content type, the body and the answer's headers, and the path the request reached
/// the server with. That path can differ from the one written in the request: the client folds ".." and "%2e%2e" away before
/// it sends, so "/api/v1/reviews/%2e%2e/%2e%2e/.." arrives as "/" (#862).
/// </summary>
internal sealed record ApiAnswer(int Status, string? ContentType, string Body, string Headers, string SentPath);

/// <summary>
/// The app with the API on and two finished runs, A and B, for the fuzzing of the API (#817). Every call comes from a
/// new client address, so the call limits of one address never turn a long search into a row of 429s; the limits
/// themselves are tested in the API's own tests.
/// </summary>
internal sealed class ApiFuzzTarget : IDisposable
{
    private readonly ApiTestHost _host = new();
    private readonly WebApplicationFactory<Program> _app;
    private readonly HttpClient _client;
    private readonly Dictionary<string, string> _tokens = new();
    public Guid RunA => Guid.Parse(_tokens["{A}"]);
    public Guid RunB => Guid.Parse(_tokens["{B}"]);
    public string KeyA => _tokens["{keyA}"];
    public string KeyB => _tokens["{keyB}"];
    public ApiTestHost Host => _host;

    public ApiFuzzTarget()
    {
        _app = _host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IStartupFilter, FreshAddress>()));
        _client = _app.CreateClient();
        foreach (var name in new[] { "A", "B" })
        {
            using var response = ReviewApiTests.PostAsync(_client, ReviewApiTests.GoodBody()).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            var started = response.Content.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult();
            var id = started.GetProperty("id").GetGuid();
            _host.WaitForFinishedStatusAsync(_client, id).GetAwaiter().GetResult();
            _tokens["{" + name + "}"] = id.ToString();
            _tokens["{key" + name + "}"] = started.GetProperty("editKey").GetString()!;
        }
        _tokens["{AU}"] = RunA.ToString().ToUpperInvariant();
        _tokens["{AB}"] = "{" + RunA + "}";
        _tokens["{AN}"] = RunA.ToString("N");
    }

    /// <summary>Puts the runs' ids and edit keys in place of the tokens of a request's text.</summary>
    public string Expand(string text) => _tokens.Aggregate(text, (t, token) => t.Replace(token.Key, token.Value))
        .Replace("{RANDOM}", NoRun.ToString());

    /// <summary>The id that "{RANDOM}" stands for: no run has it.</summary>
    public Guid NoRun { get; } = Guid.NewGuid();

    /// <summary>Sends the request, or returns null when the client cannot even write it (a path or header .NET refuses).</summary>
    public ApiAnswer? Send(FsFuzz.ApiRequest request)
    {
        using var message = new HttpRequestMessage();
        try
        {
            message.Method = new HttpMethod(request.Method);
            message.RequestUri = new Uri(Expand(request.Path + request.Query), UriKind.Relative);
            foreach (var (name, value) in request.Headers) message.Headers.TryAddWithoutValidation(name, Expand(value));
            if (request.Body != null)
            {
                message.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(Expand(request.Body)));
                message.Content.Headers.Remove("Content-Type");
                if (request.ContentType != null && !message.Content.Headers.TryAddWithoutValidation("Content-Type", request.ContentType)) return null;
            }
        }
        catch (Exception e) when (e is UriFormatException or FormatException or ArgumentException or InvalidOperationException) { return null; }
        using var response = _client.SendAsync(message).GetAwaiter().GetResult();
        byte[] bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        var encodings = response.Content.Headers.ContentEncoding;
        if (encodings.Count > 0)
        {
            using var packed = new MemoryStream(bytes);
            using Stream unpacked = encodings.Contains("br") ? new BrotliStream(packed, CompressionMode.Decompress)
                : encodings.Contains("gzip") ? new GZipStream(packed, CompressionMode.Decompress) : packed;
            using var plain = new MemoryStream();
            unpacked.CopyTo(plain);
            bytes = plain.ToArray();
        }
        string body = Encoding.UTF8.GetString(bytes);
        return new ApiAnswer((int)response.StatusCode, response.Content.Headers.ContentType?.MediaType, body, response.Headers.ToString(),
            response.RequestMessage?.RequestUri?.AbsolutePath ?? message.RequestUri!.ToString());
    }

    /// <summary>The operations the app declares at /openapi/v1.json: "METHOD /path" to the status codes and the content types it lists.</summary>
    public Dictionary<string, Dictionary<int, string[]>> Operations()
    {
        var spec = _client.GetFromJsonAsync<JsonElement>("/openapi/v1.json").GetAwaiter().GetResult();
        var result = new Dictionary<string, Dictionary<int, string[]>>();
        foreach (var path in spec.GetProperty("paths").EnumerateObject())
            foreach (var operation in path.Value.EnumerateObject())
            {
                var codes = new Dictionary<int, string[]>();
                foreach (var response in operation.Value.GetProperty("responses").EnumerateObject())
                    codes[int.Parse(response.Name)] = response.Value.TryGetProperty("content", out var content) ? content.EnumerateObject().Select(c => c.Name).ToArray() : Array.Empty<string>();
                result[operation.Name.ToUpperInvariant() + " " + path.Name] = codes;
            }
        return result;
    }

    public void Dispose()
    {
        _client.Dispose();
        _app.Dispose();
        _host.Dispose();
    }

    private sealed class FreshAddress : IStartupFilter
    {
        private static int _next;

        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                int n = System.Threading.Interlocked.Increment(ref _next);
                context.Connection.RemoteIpAddress = new IPAddress(new byte[] { 10, (byte)(n >> 16), (byte)(n >> 8), (byte)n });
                return nextMiddleware();
            });
            next(app);
        };
    }
}
