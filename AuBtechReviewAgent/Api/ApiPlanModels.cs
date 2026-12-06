using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The answer of POST /api/v1/reviews/plan (#842): what a start with this body would do, found without starting anything:
// no run, no file, no model call. CanStart is true when a start would be accepted with the flags the body already accepts.
// The input check is the input guard's verdict: the phrases in the fields that read like instructions to the model. A
// start with any of them is refused until the body says acceptFlaggedInput: true; they are then written to the protocol.
// The search lists the strings each database would be asked, in order; ModelWouldPropose is true when the run would add
// its own. A database is not searched when it needs a key that nobody has given. The names are the API's contract.
public sealed record ApiReviewPlan(
    bool CanStart,
    IReadOnlyList<string> Errors,
    ApiPlanInputCheck InputCheck,
    ApiPlanSearch Search,
    IReadOnlyList<ApiPlanDatabase> Databases,
    IReadOnlyList<string> Keys,
    string? Protocol,
    string Note);

public sealed record ApiPlanInputCheck(bool NeedsAcceptFlaggedInput, bool FlaggedInputAccepted, IReadOnlyList<ApiPlanFlag> Flags);

public sealed record ApiPlanFlag(string Field, string Phrase, string Excerpt);

public sealed record ApiPlanSearch(string Query, IReadOnlyList<string> Strings, bool ModelWouldPropose, int MaxResultsPerDatabase, IReadOnlyList<ApiPlanSource> PerDatabase);

public sealed record ApiPlanSource(string Key, IReadOnlyList<string> Strings);

public sealed record ApiPlanDatabase(string Key, string Name, bool Searched, string KeyUsed);
