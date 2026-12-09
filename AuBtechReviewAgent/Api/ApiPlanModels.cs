using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The answer of POST /api/v1/reviews/plan (#842): what a start with this body would do, found without starting anything:
// no run, no file, no model call. CanStart is true when a start would be accepted with the flags the body already accepts.
// The input check is the input guard's verdict: the phrases in the fields that read like instructions to the model. A
// start with any of them is refused until the body says acceptFlaggedInput: true; they are then written to the protocol.
// The search lists the strings each database would be asked, in order; ModelWouldPropose is true when the run would add
// its own. A database is not searched when it needs a key that nobody has given. The names are the API's contract.
// Matches is there only when the body asks with countMatches (#1385): each search string's total per database, read
// from the database's own answer (SearchHits), never from the model. A total that failed is null with its error. NearZero
// marks a string every answering database found next to nothing for, and Warning says so in a sentence written in code.
// When the count was not made (errors in the body, or the count limit) the strings are empty and Note says why.
public sealed record ApiReviewPlan(
    bool CanStart,
    IReadOnlyList<string> Errors,
    ApiPlanInputCheck InputCheck,
    ApiPlanSearch Search,
    IReadOnlyList<ApiPlanDatabase> Databases,
    IReadOnlyList<string> Keys,
    string? Protocol,
    string Note)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ApiPlanMatches? Matches { get; init; }
}

public sealed record ApiPlanMatches(IReadOnlyList<ApiPlanStringMatches> Strings, string? Warning, string Note);

public sealed record ApiPlanStringMatches(string SearchString, bool NearZero, IReadOnlyList<ApiPlanDatabaseMatches> Databases);

public sealed record ApiPlanDatabaseMatches(string Key, string Name, int? Total, string? Error);

public sealed record ApiPlanInputCheck(bool NeedsAcceptFlaggedInput, bool FlaggedInputAccepted, IReadOnlyList<ApiPlanFlag> Flags);

public sealed record ApiPlanFlag(string Field, string Phrase, string Excerpt);

public sealed record ApiPlanSearch(string Query, IReadOnlyList<string> Strings, bool ModelWouldPropose, int MaxResultsPerDatabase, IReadOnlyList<ApiPlanSource> PerDatabase);

public sealed record ApiPlanSource(string Key, IReadOnlyList<string> Strings);

public sealed record ApiPlanDatabase(string Key, string Name, bool Searched, string KeyUsed);
