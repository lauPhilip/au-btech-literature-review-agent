using System;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The protocol of a lean grey literature review (docs/roadmap/grey-review.md, step W-2), written in code from the plan
// before anything is searched, never by the model. Its SHA-256 is kept with the plan, so a later change can be seen. It
// states the question, the search engine and what is kept of its answers (Tavily's terms forbid keeping them, so only
// the addresses of the hits are kept), each search string and whether the model proposed it, the dates and sites, the
// hits kept per string, the credits the search will use, the single screening against the question, the page
// snapshots, and what this review leaves out on purpose compared with Garousi et al. (2019), so a reader does not have
// to guess. Instruction-like text the person confirmed is listed, one line each.
public static class WebProtocolText
{
    public static string Write(WebReviewPlan plan, Guid runId, DateTime createdUtc, string screeningModel = "")
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Review protocol: Grey Literature Review (web review)");
        sb.AppendLine();
        sb.AppendLine($"- Run: {runId}");
        sb.AppendLine($"- Written: {createdUtc:yyyy-MM-dd HH:mm} UTC, before any search");
        sb.AppendLine("- Review type: a lean review of what the open web says about one question, every citation checked against the page it cites");
        sb.AppendLine();
        sb.AppendLine("## 1. Question");
        sb.AppendLine();
        sb.AppendLine(plan.Question);
        sb.AppendLine();
        sb.AppendLine("## 2. Search");
        sb.AppendLine();
        sb.AppendLine("- Search engine: the Tavily search API, basic depth, one request per search string");
        sb.AppendLine("- What is kept of its answers: the search string, when it ran, Tavily's request id and the address of each hit in Tavily's order. Tavily's terms forbid keeping its answers, so titles and snippets are used to screen and then dropped; what a page says comes from the run's own snapshot of it.");
        sb.AppendLine($"- Hits kept per search string: at most {plan.Results}");
        sb.AppendLine($"- Searches planned: {plan.SearchStrings.Count} ({plan.Credits} Tavily credit{(plan.Credits == 1 ? "" : "s")})");
        sb.AppendLine($"- Pages changed: {Dates(plan)}");
        sb.AppendLine($"- Sites searched: {(plan.Sites.Count == 0 ? "the whole web" : "only " + string.Join(", ", plan.Sites))}");
        sb.AppendLine($"- Sites left out: {(plan.ExcludedSites.Count == 0 ? "none" : string.Join(", ", plan.ExcludedSites))}");
        sb.AppendLine();
        sb.AppendLine("Search strings:");
        for (int i = 0; i < plan.SearchStrings.Count; i++)
            sb.AppendLine($"{i + 1}. {plan.SearchStrings[i]}{(plan.WasProposed(plan.SearchStrings[i]) ? " (proposed by the model, accepted by the reviewer)" : "")}");
        var unused = plan.StringsProposed.Where(p => !plan.SearchStrings.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unused.Count > 0) sb.AppendLine($"Proposed by the model and not used: {string.Join("; ", unused)}");
        sb.AppendLine();
        sb.AppendLine("## 3. Screening and reading");
        sb.AppendLine();
        sb.AppendLine($"- Every hit is screened once against the question, from its title and the search engine's snippet{(screeningModel.Length > 0 ? $", by {screeningModel}" : "")}, and the decision and its reason are kept.");
        sb.AppendLine("- Duplicate hits are merged by their address.");
        sb.AppendLine("- Each kept page is read politely (robots.txt first, each site paced), and its readable text is kept as a snapshot with its SHA-256 and the date it was read. A page that cannot be read is recorded with the reason.");
        sb.AppendLine("- Each source is labelled with its kind and date; no quality score is given and no source is left out for one.");
        sb.AppendLine();
        sb.AppendLine("## 4. Not done in this review");
        sb.AppendLine();
        sb.AppendLine("Compared with the guidelines of Garousi, Felderer and Mäntylä (2019), this review leaves out the planning questions on need and audience, a second screening, the quality checklist and its cut-off, the systematic map and the academic literature. The Multivocal Literature Review does all of these.");
        if (plan.InputFlags.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Text that reads like instructions, confirmed by the reviewer");
            sb.AppendLine();
            foreach (var flag in plan.InputFlags) sb.AppendLine($"- {flag}");
        }
        return sb.ToString();
    }

    public static string Dates(WebReviewPlan plan) => (plan.Since, plan.Before) switch
    {
        (null, null) => "any date",
        ({ } since, null) => $"on or after {since:yyyy-MM-dd}",
        (null, { } before) => $"before {before:yyyy-MM-dd}",
        ({ } since, { } before) => $"on or after {since:yyyy-MM-dd} and before {before:yyyy-MM-dd}",
    };
}
