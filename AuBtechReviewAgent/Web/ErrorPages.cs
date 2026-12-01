using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace AuBtechReviewAgent;

/// <summary>
/// A page for every error status, not only for a missing page and an exception (issue #798). A response that ends with
/// an error status and no body (a download that is gone, a method the address does not take) is shown to a browser as a
/// page that says in plain words what happened and where to go next, under the status it had. A request that does not
/// ask for HTML, such as the API, the MCP server or a script, keeps the bare status it had, so no client gets a page it
/// cannot read. A response that already has a body keeps it: the API's problem answers and the rate limit's message.
/// </summary>
public static class ErrorPages
{
    /// <summary>The address an error status is shown at; {0} is the status code.</summary>
    public const string PathFormat = "/error/{0}";

    /// <summary>What a page says for one status: its title, its heading and a sentence on what to do.</summary>
    public sealed record ErrorPage(int Code, string Title, string Heading, string Text);

    private static readonly Dictionary<int, ErrorPage> Pages = new[]
    {
        new ErrorPage(400, "Bad request", "The request could not be read",
            "Something in the address or the form was not in a form the site understands. Go back and try again, or start from the overview."),
        new ErrorPage(401, "Sign-in needed", "This needs a key",
            "This address answers only with a valid key. The pages of the site need none; the API needs your own key."),
        new ErrorPage(403, "Not allowed", "You cannot open this",
            "The site does not allow this request. A review's editing needs its edit key, and some files are only for the person who ran the review."),
        new ErrorPage(404, "Page not found", "This page does not exist",
            "The link may be mistyped, or it pointed to a review that has been deleted. Reviews are kept for a few days after they finish."),
        new ErrorPage(405, "Not allowed here", "This address does not take that request",
            "The address exists, but not for this kind of request. Open it as a normal link, or start from the overview."),
        new ErrorPage(408, "Too slow", "The request took too long",
            "The connection was too slow to finish the request. Check your connection and try again."),
        new ErrorPage(410, "Gone", "This is no longer here",
            "What was at this address has been removed for good. Reviews are kept for a few days after they finish."),
        new ErrorPage(413, "Too large", "The request was too large",
            "What was sent is larger than the site accepts. Shorten the text or send a smaller file."),
        new ErrorPage(414, "Address too long", "The address is too long",
            "The address has more characters than the site accepts. Check the link, or start from the overview."),
        new ErrorPage(415, "Wrong format", "The site cannot read this format",
            "What was sent is in a format this address does not take."),
        new ErrorPage(429, "Too many requests", "Too many requests at once",
            "Your network address sent more requests than the site allows in a minute. Wait a minute and try again."),
        new ErrorPage(500, "Error", "Something went wrong on the server",
            "Please try again. If it keeps happening, report it with the request ID below, so the error can be found in the server log."),
        new ErrorPage(502, "Bad gateway", "The site could not be reached",
            "A server between you and the site gave a wrong answer. Try again in a minute."),
        new ErrorPage(503, "Not available", "The site is busy or being updated",
            "The site cannot answer right now, often because a new version is being installed. Try again in a few minutes."),
        new ErrorPage(504, "Timed out", "The site did not answer in time",
            "A server between you and the site waited too long for an answer. Try again in a minute."),
    }.ToDictionary(p => p.Code);

    /// <summary>The page for <paramref name="code"/>; a code without its own page gets the general one for its class.</summary>
    public static ErrorPage For(int code) =>
        Pages.TryGetValue(code, out var page) ? page
        : code is >= 500 and <= 599 ? Pages[500] with { Code = code }
        : new ErrorPage(code, "Error", "The request could not be answered", "Go back and try again, or start from the overview.");

    /// <summary>Whether the request ID is worth showing: for a fault on the server, which the log can find.</summary>
    public static bool ShowsRequestId(int code) => code is >= 500 and <= 599;

    /// <summary>
    /// Whether an error status of this request is shown as a page: a browser's GET or HEAD that asks for HTML. A POST is
    /// left alone, since showing a page for it would run the form's checks again.
    /// </summary>
    public static bool Applies(HttpRequest request) =>
        (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        && request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    /// <summary>Shows an error status with no body as its page, at <see cref="PathFormat"/>, for the requests <see cref="Applies"/> covers.</summary>
    public static void Use(WebApplication app)
    {
        app.UseStatusCodePagesWithReExecute(PathFormat, createScopeForStatusCodePages: true);
        app.Use((context, next) =>
        {
            if (!Applies(context.Request) && context.Features.Get<IStatusCodePagesFeature>() is { } feature) feature.Enabled = false;
            return next(context);
        });
    }
}
