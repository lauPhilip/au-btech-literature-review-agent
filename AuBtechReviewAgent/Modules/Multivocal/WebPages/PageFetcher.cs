using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UglyToad.PdfPig;

namespace AuBtechReviewAgent;

// Fetches web pages for their snapshots, politely and safely: robots.txt is read first and obeyed for our product token
// (RobotsRules), one request per second per site at most (MinInterval, longer if the site's Crawl-delay asks; a site
// asking for more than MaxCrawlDelay is not fetched at all, rather than holding the run up), nothing behind a sign-in,
// at most 10 MB, and only web pages, plain text and PDFs. A page must arrive within DefaultDeadline of the request,
// redirects included, so a server that sends it a byte at a time cannot hold a run up; the time spent waiting for the
// site's turn does not count. Redirects are followed one at a time, so every hop is checked the same way. A Location
// such as "/login" is relative, but on Linux and macOS .NET reads it as an absolute file path, so a file address is
// resolved against the page instead. Only public addresses are connected to: an address that resolves to the server
// itself or its private network is refused, whatever the link says.
//
// FetchedPage is what fetching one page gave: its text from the final address after redirects, or why it was not
// fetched (robots.txt, a sign-in, the size, the type); what was taken out of the text because a reader never sees it
// (#369), and the readable text that was hidden, for the scan for instruction-like phrases. The app keeps one fetcher,
// with its own robots.txt cache and pacing, for all runs; the handler, delay, deadline and clock are for tests. The
// charset is the one the server names, else the one the page declares, else UTF-8, with windows-1252 and other page
// charsets registered. In a PDF, letters a reader never sees are left out (#534), and PdfPig's own exception types for
// damaged files mean the PDF could not be read.
public sealed record FetchedPage(string Url, string FinalUrl, int? Status, string ContentType, string Title, string Text, string? NotFetched,
    HiddenTextRemoved? Removed = null, string HiddenText = "");

public sealed partial class PageFetcher
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const int MaxRedirects = 5;
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1);

    public static readonly TimeSpan MaxCrawlDelay = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan DefaultDeadline = TimeSpan.FromSeconds(90);

    private static readonly Regex SignInPath = new(@"(^|/)(login|log-in|signin|sign-in|sign_in|sso|auth|oauth2?|account/login)(/|$|\?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private readonly HttpClient _client;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly Func<DateTime> _clock;
    private readonly TimeSpan _deadline;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _hostGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _nextRequest = new(StringComparer.OrdinalIgnoreCase);

    static PageFetcher() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public PageFetcher(HttpMessageHandler? handler = null, Func<TimeSpan, Task>? delay = null, TimeSpan? deadline = null, Func<DateTime>? clock = null)
    {
        _client = new HttpClient(handler ?? PublicOnlyHandler()) { Timeout = TimeSpan.FromSeconds(60) };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(OpenSourceHttp.UserAgent);
        _delay = delay ?? (wait => Task.Delay(wait));
        _deadline = deadline ?? DefaultDeadline;
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    public async Task<FetchedPage> FetchAsync(string url)
    {
        string current = url;
        using var deadline = new FetchDeadline(_deadline);
        try
        {
            return await FetchWithinAsync(url, deadline, hop => current = hop);
        }
        catch (OperationCanceledException) when (deadline.Passed)
        {
            return NotFetched(url, current, null, $"the site took more than {_deadline.TotalSeconds:0} seconds to send the page");
        }
    }

    private async Task<FetchedPage> FetchWithinAsync(string url, FetchDeadline deadline, Action<string> atHop)
    {
        string current = url;
        for (int hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!PrismaReviewEngine.IsWebAddress(current) || !Uri.TryCreate(current, UriKind.Absolute, out var uri))
                return NotFetched(url, current, null, "not a web address");
            if (SignInPath.IsMatch(uri.AbsolutePath))
                return NotFetched(url, current, null, "the address is a sign-in page");

            var rules = await RobotsFor(uri);
            if (!rules.Allows(uri.PathAndQuery))
                return NotFetched(url, current, null, ReferenceEquals(rules, RobotsRules.DisallowAll)
                    ? "the site's robots.txt could not be read, so nothing on the site is fetched"
                    : $"{rules.Why} does not allow it");
            if (rules.CrawlDelay > MaxCrawlDelay)
                return NotFetched(url, current, null, $"the site asks for {rules.CrawlDelay.Value.TotalSeconds:0} seconds between requests");

            using var response = await PacedGetAsync(uri, rules.CrawlDelay, "text/html,application/xhtml+xml,text/plain;q=0.9,application/pdf;q=0.8", deadline);
            int status = (int)response.StatusCode;
            if (status is >= 300 and < 400 && response.Headers.Location is Uri location)
            {
                current = Resolve(uri, location).ToString();
                atHop(current);
                continue;
            }
            if (status is 401 or 403 or 407)
                return NotFetched(url, current, status, $"the site needs a sign-in or refused access ({status})");
            if (!response.IsSuccessStatusCode)
                return NotFetched(url, current, status, $"the site answered {status} {response.ReasonPhrase}".TrimEnd());
            return await ReadAsync(url, current, status, response, deadline.Token);
        }
        return NotFetched(url, current, null, $"more than {MaxRedirects} redirects");
    }

    private static async Task<FetchedPage> ReadAsync(string url, string finalUrl, int status, HttpResponseMessage response, CancellationToken cancel)
    {
        string type = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
        bool html = type is "text/html" or "application/xhtml+xml";
        bool pdf = type == "application/pdf";
        if (!html && !pdf && type != "text/plain")
            return NotFetched(url, finalUrl, status, $"not a web page, text or PDF ({(type.Length > 0 ? type : "no type")})");
        if (response.Content.Headers.ContentLength > MaxBytes)
            return NotFetched(url, finalUrl, status, "larger than 10 MB");

        using var buffer = new MemoryStream();
        await using (var input = await response.Content.ReadAsStreamAsync(cancel))
        {
            if (!await FullTextDownloader.CopyWithLimitAsync(input, buffer, MaxBytes, cancel))
                return NotFetched(url, finalUrl, status, "larger than 10 MB");
        }
        byte[] bytes = buffer.ToArray();

        try
        {
            string title;
            CleanedText text;
            if (pdf)
            {
                if (!Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1024)).Contains("%PDF-"))
                    return NotFetched(url, finalUrl, status, "said it was a PDF but is not one");
                (title, text) = PdfText(bytes);
            }
            else
            {
                string decoded = Decode(bytes, response.Content.Headers.ContentType);
                title = html ? PageText.TitleOf(decoded) : "";
                text = html ? PageText.Read(decoded) : PageText.ReadPlain(decoded);
            }
            if (text.Text.Length == 0)
                return NotFetched(url, finalUrl, status, "no readable text (the page may need JavaScript, or the PDF is scanned)");
            return new FetchedPage(url, finalUrl, status, type, title, text.Text, null,
                HiddenTextRemoved.Of(text.InvisibleCharacters, text.HiddenElements), text.Hidden);
        }
        catch (RegexMatchTimeoutException)
        {
            return NotFetched(url, finalUrl, status, "the page could not be read in time");
        }
        catch (Exception ex) when (pdf && ex is not OutOfMemoryException)
        {
            return NotFetched(url, finalUrl, status, "the PDF could not be read");
        }
    }

    private static (string Title, CleanedText Text) PdfText(byte[] bytes)
    {
        using var document = PdfDocument.Open(bytes);
        string title = document.Information?.Title?.Trim() ?? "";
        var text = new StringBuilder();
        var hidden = new StringBuilder();
        int parts = 0;
        foreach (var (_, page) in PdfVisibleText.Pages(document))
        {
            text.Append(page.Text).Append('\n');
            parts += page.HiddenParts;
            if (page.Hidden.Length > 0) hidden.Append(page.Hidden).Append('\n');
        }
        var plain = PageText.ReadPlain(text.ToString());
        return (title, plain with { HiddenElements = plain.HiddenElements + parts, Hidden = plain.Hidden + hidden });
    }

    public static string Decode(byte[] bytes, MediaTypeHeaderValue? contentType)
    {
        string? charset = contentType?.CharSet?.Trim('"', ' ');
        if (string.IsNullOrEmpty(charset))
        {
            var meta = Regex.Match(Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096)),
                @"<meta[^>]+charset\s*=\s*[""']?([\w\-]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            if (meta.Success) charset = meta.Groups[1].Value;
        }
        Encoding encoding;
        try { encoding = string.IsNullOrEmpty(charset) ? Encoding.UTF8 : Encoding.GetEncoding(charset); }
        catch (ArgumentException) { encoding = Encoding.UTF8; }
        string text = encoding.GetString(bytes);
        return text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
    }

    private async Task<HttpResponseMessage> PacedGetAsync(Uri uri, TimeSpan? crawlDelay, string accept, FetchDeadline deadline)
    {
        string host = uri.Host;
        var gate = _hostGates.GetOrAdd(host, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            if (_nextRequest.TryGetValue(host, out var next) && next > DateTime.UtcNow)
                await _delay(next - DateTime.UtcNow);
            var interval = crawlDelay > MinInterval ? crawlDelay.Value : MinInterval;
            _nextRequest[host] = DateTime.UtcNow + interval;

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd(accept);
            deadline.Start();
            return await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        }
        finally
        {
            gate.Release();
        }
    }

    public static Uri Resolve(Uri page, Uri location) =>
        location.IsAbsoluteUri && !location.IsFile ? location : new Uri(page, location.OriginalString);

    private static FetchedPage NotFetched(string url, string finalUrl, int? status, string why) =>
        new(url, finalUrl, status, "", "", "", why);
}
