namespace AuBtechReviewAgent;

/// <summary>TraceableAI and Rayyan (issue #629): the established tool for team screening, conceded as such.</summary>
public static class CompareRayyan
{
    public const string Path = Compare.BasePath + "/rayyan";

    public static readonly Guides.Page Page = new(
        Path,
        "TraceableAI and Rayyan",
        "Compare",
        "TraceableAI and Rayyan",
        "How TraceableAI compares with Rayyan. Rayyan helps your team screen. TraceableAI runs the review and then checks its own text.",
        $"Rayyan is the tool most review teams already know. It helps people screen together, and it does that very well. This page says what it does, where it is ahead, and how TraceableAI differs. We read Rayyan's home page on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("what", "What Rayyan is", new[]
            {
                "Rayyan calls itself the world's number one platform for systematic reviews. It says over a million researchers use it, at more than 30,000 institutions in over 190 countries. Its steps run from import, team invites and removing duplicates, through two rounds of screening, to data, risk of bias and the report.",
                "AI helps along the way. A feature called ResearchPilot rates how relevant each record is and can act as a reviewer. Another can pull data out of papers. Rayyan says it can find duplicates among up to 200,000 references.",
            }),
            new("strengths", "Where Rayyan is strong", new[]
            {
                "Rayyan is built for teams. People get roles, split the work into parts, and manage the team in one place. It works at a scale few tools reach, and its users include named researchers and a WHO research team. This is a mature product, and we say so plainly.",
            }),
            new("difference", "Where the two differ", new[]
            {
                "In Rayyan, people make the screening choices. The AI sorts and suggests. Rayyan does not write the review, so there is no text of its own to check. What you take away is your team's decisions and the export.",
                "TraceableAI runs the review itself and then checks the text it wrote. Every citation gets a verdict that rests on a quote [found in the paper](/guides/verify-ai-citations). Rayyan screens with you. TraceableAI does the work and shows its receipts.",
            }),
            new("choose", "Which to use", new[]
            {
                "A team doing a review to Cochrane standards today should use Rayyan, or TraceableAI with a person reviewing every screening choice. Use TraceableAI on its own when you need a first full review fast, with a record you can check and hand on.",
            }),
            new("checked", "What we read", new[]
            {
                $"On {Compare.Checked} we read [Rayyan's home page](https://www.rayyan.ai/). The numbers above are the ones it gave that day.",
            }),
        });
}
